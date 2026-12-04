// ---------------------------------------------------------------------------
//  POST /api/sumup            → crée un paiement SumUp (renvoie un identifiant)
//  GET  /api/sumup?id=…       → vérifie ce paiement et active l'abonnement
// ---------------------------------------------------------------------------
//  Un seul fichier, deux usages. Les clés vivent ici, dans les variables
//  d'environnement Vercel — jamais dans la page web.
//
//  À RENSEIGNER SUR VERCEL (Settings → Environment Variables) :
//    SUMUP_API_KEY        la clé secrète SumUp        (sup_sk_…)
//    SUMUP_MERCHANT_CODE  le code marchand (8 car.)   (MH…)
//    SITE_URL             l'adresse publique du site
//    SUPABASE_URL         https://bihdcohcjnzdtfeisfwj.supabase.co
//    SUPABASE_ANON_KEY    la clé publique « anon »
//    SUPABASE_SERVICE_KEY la clé « service_role » (activation seulement)
// ---------------------------------------------------------------------------

const PLANS = {
  basic: { montant: 1.0, libelle: 'SIRIUS Basic — 1 mois' },
  plus:  { montant: 3.0, libelle: 'SIRIUS Plus — 1 mois' },
  max:   { montant: 5.0, libelle: 'SIRIUS Max — 1 mois' }
};

const sumup = (cle) => ({
  'content-type': 'application/json',
  authorization: 'Bearer ' + cle
});

async function creerPaiement(req, res) {
  const cle = process.env.SUMUP_API_KEY;
  const marchand = process.env.SUMUP_MERCHANT_CODE;

  if (!cle || !marchand) {
    return res.status(503).json({
      error: 'sumup_non_configure',
      message:
        "Paiement par carte pas encore activé : ajoutez SUMUP_API_KEY et " +
        "SUMUP_MERCHANT_CODE dans les variables d'environnement Vercel, puis redéployez."
    });
  }

  let corps = req.body;
  if (typeof corps === 'string') {
    try { corps = JSON.parse(corps); } catch (e) { corps = {}; }
  }
  corps = corps || {};

  const plan = String(corps.plan || '').toLowerCase();
  const tarif = PLANS[plan];
  if (!tarif) return res.status(400).json({ error: 'plan_inconnu' });

  const reference =
    'sirius-' + plan + '-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 8);
  const site = (process.env.SITE_URL || '').replace(/\/+$/, '');

  try {
    const r = await fetch('https://api.sumup.com/v0.1/checkouts', {
      method: 'POST',
      headers: sumup(cle),
      body: JSON.stringify({
        checkout_reference: reference,
        amount: tarif.montant,
        currency: 'EUR',
        merchant_code: marchand,
        description: tarif.libelle,
        redirect_url: site ? site + '/?paiement=retour' : undefined
      })
    });

    const texte = await r.text();
    if (!r.ok) {
      return res.status(502).json({ error: 'sumup_refus', detail: texte.slice(0, 400) });
    }

    let d = {};
    try { d = JSON.parse(texte); } catch (e) { d = {}; }
    if (!d.id) return res.status(502).json({ error: 'reponse_sumup_invalide', detail: texte.slice(0, 400) });

    return res.status(200).json({ id: d.id, reference, montant: tarif.montant, devise: 'EUR' });
  } catch (e) {
    return res.status(502).json({ error: 'reseau', detail: String(e && e.message ? e.message : e) });
  }
}

async function utilisateurDepuisJeton(entete, url, anonKey) {
  const jeton = String(entete || '').replace(/^Bearer\s+/i, '').trim();
  if (!jeton) return null;
  const r = await fetch(url + '/auth/v1/user', {
    headers: { apikey: anonKey, authorization: 'Bearer ' + jeton }
  });
  if (!r.ok) return null;
  const u = await r.json().catch(() => null);
  return u && u.id ? u : null;
}

async function activer(url, serviceKey, userId, plan) {
  const r = await fetch(url + '/rest/v1/rpc/sirius_activer_abonnement', {
    method: 'POST',
    headers: {
      apikey: serviceKey,
      authorization: 'Bearer ' + serviceKey,
      'content-type': 'application/json'
    },
    body: JSON.stringify({ p_user: userId, p_plan: plan, p_jours: 31 })
  });
  return r.ok;
}

async function verifierPaiement(req, res) {
  const id = String((req.query && req.query.id) || '').trim();
  if (!id) return res.status(400).json({ error: 'id_manquant' });

  const cle = process.env.SUMUP_API_KEY;
  if (!cle) {
    return res.status(503).json({ status: 'PENDING', active: false, error: 'sumup_non_configure' });
  }

  let paiement = null;
  try {
    const r = await fetch('https://api.sumup.com/v0.1/checkouts/' + encodeURIComponent(id), {
      headers: sumup(cle)
    });
    if (r.ok) paiement = await r.json();
  } catch (e) {
    return res.status(502).json({ status: 'PENDING', active: false, error: 'reseau' });
  }

  if (!paiement) return res.status(404).json({ status: 'PENDING', active: false, error: 'introuvable' });

  const ref = String(paiement.checkout_reference || '');
  const plan = /-basic-/.test(ref) ? 'basic' : /-max-/.test(ref) ? 'max' : 'plus';
  const etat = paiement.status || 'PENDING';

  if (etat !== 'PAID') return res.status(200).json({ status: etat, active: false, plan });

  const url = (process.env.SUPABASE_URL || '').replace(/\/+$/, '');
  const serviceKey = process.env.SUPABASE_SERVICE_KEY;
  const anonKey = process.env.SUPABASE_ANON_KEY;

  if (!url || !serviceKey || !anonKey) {
    return res.status(200).json({
      status: 'PAID',
      active: false,
      plan,
      message: 'Paiement encaissé. Ajoutez SUPABASE_URL, SUPABASE_ANON_KEY et SUPABASE_SERVICE_KEY pour l’activation automatique.'
    });
  }

  const u = await utilisateurDepuisJeton(req.headers.authorization, url, anonKey);
  if (!u) {
    return res.status(200).json({
      status: 'PAID',
      active: false,
      plan,
      message: 'Paiement encaissé. Reconnectez-vous avec le même compte pour l’activation.'
    });
  }

  const ok = await activer(url, serviceKey, u.id, plan);
  return res.status(200).json({ status: 'PAID', active: ok, plan });
}

module.exports = async (req, res) => {
  res.setHeader('Cache-Control', 'no-store');
  if (req.method === 'POST') return creerPaiement(req, res);
  if (req.method === 'GET') return verifierPaiement(req, res);
  return res.status(405).json({ error: 'method_not_allowed' });
};

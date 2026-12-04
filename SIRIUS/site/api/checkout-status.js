// ---------------------------------------------------------------------------
//  GET /api/checkout-status?id=... — vérifie un paiement puis ouvre l'accès
// ---------------------------------------------------------------------------
//  1. On redemande l'état à SumUp (source de vérité, jamais le navigateur).
//  2. Si le paiement est PAID et que la personne est authentifiée, on active
//     l'abonnement avec la clé service_role (jamais exposée au navigateur).
// ---------------------------------------------------------------------------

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

module.exports = async (req, res) => {
  res.setHeader('Cache-Control', 'no-store');

  const id = String((req.query && req.query.id) || '').trim();
  if (!id) return res.status(400).json({ error: 'id_manquant' });

  const cle = process.env.SUMUP_API_KEY;
  if (!cle) {
    return res.status(503).json({
      error: 'sumup_non_configure',
      status: 'PENDING',
      active: false,
      message: 'Paiement pas encore activé (SUMUP_API_KEY absente).'
    });
  }

  let paiement = null;
  try {
    const r = await fetch('https://api.sumup.com/v0.1/checkouts/' + encodeURIComponent(id), {
      headers: { authorization: 'Bearer ' + cle }
    });
    if (r.ok) paiement = await r.json();
  } catch (e) {
    return res.status(502).json({ error: 'reseau', status: 'PENDING', active: false });
  }

  if (!paiement) {
    return res.status(404).json({ error: 'paiement_introuvable', status: 'PENDING', active: false });
  }

  // Le plan se déduit de la référence créée par /api/checkout.
  const plan = /-max-/.test(String(paiement.checkout_reference || '')) ? 'max' : 'plus';
  const etat = paiement.status || 'PENDING';

  if (etat !== 'PAID') {
    return res.status(200).json({ status: etat, active: false, plan: plan });
  }

  const url = (process.env.SUPABASE_URL || '').replace(/\/+$/, '');
  const serviceKey = process.env.SUPABASE_SERVICE_KEY;
  const anonKey = process.env.SUPABASE_ANON_KEY;

  if (!url || !serviceKey || !anonKey) {
    // Paiement encaissé, mais activation automatique pas branchée.
    return res.status(200).json({
      status: 'PAID',
      active: false,
      plan: plan,
      message: 'Paiement encaissé. Ajoutez SUPABASE_URL, SUPABASE_ANON_KEY et SUPABASE_SERVICE_KEY pour l’activation automatique.'
    });
  }

  const u = await utilisateurDepuisJeton(req.headers.authorization, url, anonKey);
  if (!u) {
    return res.status(200).json({
      status: 'PAID',
      active: false,
      plan: plan,
      message: 'Paiement encaissé. Connectez-vous avec le même compte pour l’activation.'
    });
  }

  const ok = await activer(url, serviceKey, u.id, plan);

  return res.status(200).json({ status: 'PAID', active: ok, plan: plan });
};

// ---------------------------------------------------------------------------
//  POST /api/checkout — crée un paiement SumUp et renvoie son identifiant
// ---------------------------------------------------------------------------
//  La clé SumUp ne doit JAMAIS être dans la page web : elle vit ici, dans les
//  variables d'environnement Vercel (SUMUP_API_KEY, SUMUP_MERCHANT_CODE).
//  Le montant est fixé côté serveur : impossible de payer 0,01 € un Max.
// ---------------------------------------------------------------------------

const PLANS = {
  plus: { montant: 4.99, libelle: 'SIRIUS Plus — 1 mois' },
  max:  { montant: 9.99, libelle: 'SIRIUS Max — 1 mois' }
};

module.exports = async (req, res) => {
  res.setHeader('Cache-Control', 'no-store');

  if (req.method !== 'POST') {
    return res.status(405).json({ error: 'method_not_allowed' });
  }

  const cle = process.env.SUMUP_API_KEY;
  const marchand = process.env.SUMUP_MERCHANT_CODE;

  if (!cle || !marchand) {
    return res.status(503).json({
      error: 'sumup_non_configure',
      message:
        "Le paiement par carte n'est pas encore activé : ajoutez SUMUP_API_KEY et " +
        'SUMUP_MERCHANT_CODE dans les variables d’environnement Vercel, puis redéployez.'
    });
  }

  let corps = req.body;
  if (typeof corps === 'string') {
    try { corps = JSON.parse(corps); } catch (e) { corps = {}; }
  }
  corps = corps || {};

  const plan = String(corps.plan || '').toLowerCase();
  const tarif = PLANS[plan];

  if (!tarif) {
    return res.status(400).json({ error: 'plan_inconnu', message: 'Plan inconnu : plus ou max.' });
  }

  const reference =
    'sirius-' + plan + '-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2, 8);

  const site = (process.env.SITE_URL || '').replace(/\/+$/, '');

  try {
    const reponse = await fetch('https://api.sumup.com/v0.1/checkouts', {
      method: 'POST',
      headers: {
        'content-type': 'application/json',
        authorization: 'Bearer ' + cle
      },
      body: JSON.stringify({
        checkout_reference: reference,
        amount: tarif.montant,
        currency: 'EUR',
        merchant_code: marchand,
        description: tarif.libelle,
        redirect_url: site ? site + '/?paiement=retour' : undefined
      })
    });

    const texte = await reponse.text();

    if (!reponse.ok) {
      return res.status(502).json({
        error: 'sumup_refus',
        message: 'SumUp a refusé la création du paiement.',
        detail: texte.slice(0, 400)
      });
    }

    let donnees = {};
    try { donnees = JSON.parse(texte); } catch (e) { donnees = {}; }

    if (!donnees.id) {
      return res.status(502).json({ error: 'reponse_sumup_invalide', detail: texte.slice(0, 400) });
    }

    return res.status(200).json({
      id: donnees.id,
      reference: reference,
      montant: tarif.montant,
      devise: 'EUR'
    });
  } catch (e) {
    return res.status(502).json({ error: 'reseau', detail: String(e && e.message ? e.message : e) });
  }
};

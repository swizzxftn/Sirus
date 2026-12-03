// Création d'un paiement SumUp pour un abonnement SIRIUS.
//
// Appelé par l'application (POST, en-tête Authorization: Bearer <jeton Supabase>).
// Le montant dépend du niveau ; la référence du checkout porte l'identifiant du
// compte, ce qui permet au webhook d'activer le bon abonnement.

const SUPABASE_URL = process.env.SUPABASE_URL;
const SUPABASE_ANON_KEY = process.env.SUPABASE_ANON_KEY;
const SUMUP_API_KEY = process.env.SUMUP_API_KEY;
const PAGE_RETOUR = process.env.PAGE_RETOUR || "https://sirius.app/merci";

function montantDuNiveau(niveau) {
  const value = Number(process.env[`PRIX_NIVEAU_${niveau}`]);
  return Number.isFinite(value) && value > 0 ? value : 0;
}

export default async function handler(req, res) {
  if (req.method !== "POST") {
    res.status(405).json({ error: "Méthode non autorisée." });
    return;
  }

  const authorization = req.headers.authorization || "";
  if (!authorization.startsWith("Bearer ")) {
    res.status(401).json({ error: "Jeton manquant." });
    return;
  }

  const token = authorization.slice("Bearer ".length).trim();
  const niveau = Number((req.body || {}).niveau);

  if (![1, 2, 3].includes(niveau)) {
    res.status(400).json({ error: "Niveau invalide (1 à 3)." });
    return;
  }

  const montant = montantDuNiveau(niveau);
  if (montant <= 0) {
    res.status(503).json({ error: `Prix du niveau ${niveau} non configuré.` });
    return;
  }

  // 1. Le jeton doit correspondre à un compte réel.
  let userId;
  try {
    const whoami = await fetch(`${SUPABASE_URL}/auth/v1/user`, {
      headers: { apikey: SUPABASE_ANON_KEY, Authorization: `Bearer ${token}` }
    });

    if (!whoami.ok) {
      res.status(401).json({ error: "Session invalide ou expirée." });
      return;
    }

    const user = await whoami.json();
    userId = user.id;

    if (!userId) {
      res.status(401).json({ error: "Compte introuvable." });
      return;
    }
  } catch (error) {
    console.error("vérification du jeton", error);
    res.status(502).json({ error: "Authentification injoignable." });
    return;
  }

  // 2. Création du checkout hébergé SumUp.
  try {
    const response = await fetch("https://api.sumup.com/v0.1/checkouts", {
      method: "POST",
      headers: {
        Authorization: `Bearer ${SUMUP_API_KEY}`,
        "Content-Type": "application/json"
      },
      body: JSON.stringify({
        checkout_reference: `sirius_${userId}_${niveau}`,
        amount: montant,
        currency: "EUR",
        description: `SIRIUS — abonnement niveau ${niveau}`,
        hosted_checkout: { enabled: true },
        redirect_url: PAGE_RETOUR
      })
    });

    const data = await response.json().catch(() => ({}));

    if (!response.ok) {
      console.error("SumUp a refusé le checkout", response.status, data);
      res.status(502).json({ error: "SumUp a refusé la création du paiement." });
      return;
    }

    const url = data.hosted_checkout_url || (data.hosted_checkout && data.hosted_checkout.url);

    if (!url) {
      console.error("Réponse SumUp sans URL hébergée", data);
      res.status(502).json({ error: "SumUp n'a pas renvoyé d'adresse de paiement." });
      return;
    }

    res.status(200).json({ url, checkout_id: data.id, montant });
  } catch (error) {
    console.error("création du checkout", error);
    res.status(502).json({ error: "SumUp est injoignable." });
  }
}

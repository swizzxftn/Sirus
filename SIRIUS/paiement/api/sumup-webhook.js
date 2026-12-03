// Webhook SumUp : SumUp prévient d'un changement de statut de checkout.
//
// Le corps reçu est une simple notification { event_type, id } : elle n'est pas
// digne de confiance tant que le checkout n'a pas été relu chez SumUp. La
// signature (x-payload-signature) est vérifiée quand SUMUP_WEBHOOK_SECRET est
// défini ; l'activation, elle, dépend toujours du statut PAID renvoyé par l'API.

import crypto from "node:crypto";

const SUPABASE_URL = process.env.SUPABASE_URL;
const SUPABASE_SERVICE_ROLE = process.env.SUPABASE_SERVICE_ROLE;
const SUMUP_API_KEY = process.env.SUMUP_API_KEY;
const SUMUP_WEBHOOK_SECRET = process.env.SUMUP_WEBHOOK_SECRET;
const JOURS_ABONNEMENT = Number(process.env.JOURS_ABONNEMENT || 30);

async function corpsBrut(req) {
  const chunks = [];
  for await (const chunk of req) chunks.push(chunk);
  return Buffer.concat(chunks).toString("utf8");
}

function signatureValide(corps, entete) {
  if (!SUMUP_WEBHOOK_SECRET) return true; // sans secret, la relecture SumUp fait foi
  if (!entete) return false;

  const attendu = crypto.createHmac("sha256", SUMUP_WEBHOOK_SECRET).update(corps, "utf8").digest("hex");

  const candidats = [];
  if (entete.includes("v1=")) {
    for (const part of entete.split(",")) {
      const [, value] = part.trim().split("=");
      if (value) candidats.push(value);
    }
  } else {
    candidats.push(entete.replace(/^sha256=/, "").trim());
  }

  return candidats.some((value) => {
    const a = Buffer.from(value, "hex");
    const b = Buffer.from(attendu, "hex");
    return a.length === b.length && crypto.timingSafeEqual(a, b);
  });
}

async function lireCheckout(checkoutId) {
  const response = await fetch(`https://api.sumup.com/v0.1/checkouts/${encodeURIComponent(checkoutId)}`, {
    headers: { Authorization: `Bearer ${SUMUP_API_KEY}` }
  });

  if (!response.ok) return null;
  return response.json();
}

async function dejaTraite(checkoutId) {
  const response = await fetch(
    `${SUPABASE_URL}/rest/v1/paiements?select=checkout_id&checkout_id=eq.${encodeURIComponent(checkoutId)}`,
    {
      headers: {
        apikey: SUPABASE_SERVICE_ROLE,
        Authorization: `Bearer ${SUPABASE_SERVICE_ROLE}`
      }
    }
  );

  if (!response.ok) return false;
  const rows = await response.json();
  return Array.isArray(rows) && rows.length > 0;
}

async function abonnementActuel(userId) {
  const response = await fetch(
    `${SUPABASE_URL}/rest/v1/abonnements?select=statut,fin&user_id=eq.${encodeURIComponent(userId)}`,
    {
      headers: {
        apikey: SUPABASE_SERVICE_ROLE,
        Authorization: `Bearer ${SUPABASE_SERVICE_ROLE}`
      }
    }
  );

  if (!response.ok) return null;
  const rows = await response.json();
  return Array.isArray(rows) && rows.length > 0 ? rows[0] : null;
}

async function activer(userId, niveau, checkout) {
  const maintenant = new Date();
  const existant = await abonnementActuel(userId);

  // Un renouvellement prolonge la date de fin au lieu de la remplacer.
  let fin = new Date(maintenant.getTime() + JOURS_ABONNEMENT * 86400000);
  if (existant && existant.fin) {
    const finActuelle = new Date(existant.fin);
    if (finActuelle > maintenant && (existant.statut || "").toLowerCase() === "actif") {
      fin = new Date(finActuelle.getTime() + JOURS_ABONNEMENT * 86400000);
    }
  }

  const response = await fetch(`${SUPABASE_URL}/rest/v1/abonnements`, {
    method: "POST",
    headers: {
      apikey: SUPABASE_SERVICE_ROLE,
      Authorization: `Bearer ${SUPABASE_SERVICE_ROLE}`,
      "Content-Type": "application/json",
      Prefer: "resolution=merge-duplicates,return=minimal"
    },
    body: JSON.stringify([
      {
        user_id: userId,
        statut: "actif",
        niveau,
        fin: fin.toISOString(),
        maj: maintenant.toISOString()
      }
    ])
  });

  if (!response.ok) {
    const text = await response.text();
    console.error("activation impossible", response.status, text);
    return false;
  }

  await fetch(`${SUPABASE_URL}/rest/v1/paiements`, {
    method: "POST",
    headers: {
      apikey: SUPABASE_SERVICE_ROLE,
      Authorization: `Bearer ${SUPABASE_SERVICE_ROLE}`,
      "Content-Type": "application/json",
      Prefer: "resolution=merge-duplicates,return=minimal"
    },
    body: JSON.stringify([
      {
        checkout_id: checkout.id || checkout.checkout_reference,
        user_id: userId,
        niveau,
        montant: checkout.amount,
        devise: checkout.currency
      }
    ])
  });

  return true;
}

export default async function handler(req, res) {
  if (req.method !== "POST") {
    res.status(405).json({ error: "Méthode non autorisée." });
    return;
  }

  const corps = await corpsBrut(req);

  if (!signatureValide(corps, req.headers["x-payload-signature"])) {
    console.warn("signature de webhook invalide");
    res.status(401).json({ error: "Signature invalide." });
    return;
  }

  let evenement;
  try {
    evenement = JSON.parse(corps || "{}");
  } catch {
    res.status(400).json({ error: "Corps illisible." });
    return;
  }

  // SumUp peut introduire d'autres événements : on les ignore poliment.
  if (evenement.event_type && evenement.event_type !== "CHECKOUT_STATUS_CHANGED") {
    res.status(200).json({ ignored: true });
    return;
  }

  const checkoutId = evenement.id;
  if (!checkoutId) {
    res.status(400).json({ error: "Identifiant de checkout manquant." });
    return;
  }

  try {
    if (await dejaTraite(checkoutId)) {
      res.status(200).json({ already: true });
      return;
    }

    const checkout = await lireCheckout(checkoutId);

    if (!checkout) {
      res.status(502).json({ error: "Checkout illisible côté SumUp." });
      return;
    }

    if (checkout.status !== "PAID") {
      res.status(200).json({ status: checkout.status });
      return;
    }

    // Référence posée à la création : sirius_<identifiant du compte>_<niveau>
    const match = /^sirius_([0-9a-fA-F-]{36})_([1-3])$/.exec(checkout.checkout_reference || "");
    if (!match) {
      console.warn("référence de checkout inattendue", checkout.checkout_reference);
      res.status(200).json({ ignored: true });
      return;
    }

    const active = await activer(match[1], Number(match[2]), checkout);

    res.status(active ? 200 : 500).json({ active });
  } catch (error) {
    console.error("traitement du webhook", error);
    res.status(500).json({ error: "Traitement impossible." });
  }
}

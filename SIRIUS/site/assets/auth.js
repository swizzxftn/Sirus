// Authentification Supabase et lecture de l'abonnement, côté navigateur.
// Le mot de passe ne sort jamais d'ici : seul le jeton de session est conservé.

import { CONFIG } from "./config.js";

const STORAGE_KEY = "sirius.session";

function lireSession() {
  try {
    const brut = localStorage.getItem(STORAGE_KEY);
    return brut ? JSON.parse(brut) : null;
  } catch {
    return null;
  }
}

function ecrireSession(session) {
  if (!session) localStorage.removeItem(STORAGE_KEY);
  else localStorage.setItem(STORAGE_KEY, JSON.stringify(session));
}

function depuisReponse(data, email) {
  const expires = Number(data.expires_in || 3600);
  return {
    access_token: data.access_token,
    refresh_token: data.refresh_token,
    expires_at: Date.now() + (expires - 60) * 1000,
    user_id: data.user ? data.user.id : undefined,
    email: (data.user && data.user.email) || email || ""
  };
}

async function requeteAuth(chemin, corps) {
  const response = await fetch(`${CONFIG.supabaseUrl}/auth/v1/${chemin}`, {
    method: "POST",
    headers: {
      apikey: CONFIG.supabaseAnonKey,
      Authorization: `Bearer ${CONFIG.supabaseAnonKey}`,
      "Content-Type": "application/json"
    },
    body: JSON.stringify(corps)
  });

  const texte = await response.text();
  let data = {};
  try {
    data = texte ? JSON.parse(texte) : {};
  } catch {
    data = {};
  }

  if (!response.ok) {
    const message =
      data.msg || data.error_description || data.error || "Identifiants refusés.";
    throw new Error(traduire(message));
  }

  return data;
}

function traduire(message) {
  const texte = String(message);
  if (/invalid login credentials/i.test(texte)) return "E-mail ou mot de passe incorrect.";
  if (/email not confirmed/i.test(texte)) return "Confirmez d'abord votre adresse e-mail.";
  if (/already registered|already exists/i.test(texte)) return "Cette adresse possède déjà un compte.";
  if (/password/i.test(texte) && /least|short|weak/i.test(texte))
    return "Mot de passe trop faible : six caractères minimum.";
  if (/rate limit/i.test(texte)) return "Trop de tentatives : patientez un instant.";
  return texte;
}

export function session() {
  return lireSession();
}

export async function connexion(email, motDePasse) {
  const data = await requeteAuth("token?grant_type=password", {
    email: email.trim(),
    password: motDePasse
  });

  const stockee = depuisReponse(data, email);
  ecrireSession(stockee);
  return stockee;
}

export async function inscription(email, motDePasse) {
  const data = await requeteAuth("signup", { email: email.trim(), password: motDePasse });

  // Si la confirmation d'e-mail est désactivée, Supabase renvoie directement une session.
  if (data.access_token) {
    const stockee = depuisReponse(data, email);
    ecrireSession(stockee);
    return { connecte: true, message: "Compte créé, vous êtes connecté." };
  }

  return {
    connecte: false,
    message: "Compte créé. Vérifiez votre boîte mail pour confirmer l'adresse, puis connectez-vous."
  };
}

export function deconnexion() {
  ecrireSession(null);
}

async function rafraichir(stockee) {
  if (!stockee || !stockee.refresh_token) return null;

  try {
    const data = await requeteAuth("token?grant_type=refresh_token", {
      refresh_token: stockee.refresh_token
    });
    const neuve = depuisReponse(data, stockee.email);
    neuve.user_id = stockee.user_id || neuve.user_id;
    ecrireSession(neuve);
    return neuve;
  } catch {
    ecrireSession(null);
    return null;
  }
}

export async function sessionValide() {
  let stockee = lireSession();
  if (!stockee) return null;

  if (!stockee.expires_at || stockee.expires_at < Date.now()) {
    stockee = await rafraichir(stockee);
  }

  return stockee;
}

export async function utilisateur() {
  const stockee = await sessionValide();
  if (!stockee || !stockee.access_token) return null;

  const response = await fetch(`${CONFIG.supabaseUrl}/auth/v1/user`, {
    headers: { apikey: CONFIG.supabaseAnonKey, Authorization: `Bearer ${stockee.access_token}` }
  });

  if (!response.ok) return null;

  const user = await response.json();
  stockee.user_id = user.id;
  stockee.email = user.email || stockee.email;
  ecrireSession(stockee);
  return user;
}

/**
 * Abonnement du compte connecté.
 * Renvoie { statut, niveau, fin, actif } — la RLS garantit qu'on ne lit que sa ligne.
 */
export async function abonnement() {
  const stockee = await sessionValide();
  if (!stockee || !stockee.user_id) return null;

  const response = await fetch(
    `${CONFIG.supabaseUrl}/rest/v1/abonnements?select=statut,fin,niveau&user_id=eq.${stockee.user_id}`,
    {
      headers: { apikey: CONFIG.supabaseAnonKey, Authorization: `Bearer ${stockee.access_token}` }
    }
  );

  if (!response.ok) return null;

  const lignes = await response.json();
  if (!Array.isArray(lignes) || lignes.length === 0) {
    return { statut: "inactif", niveau: 0, fin: null, actif: false };
  }

  const ligne = lignes[0];
  const fin = ligne.fin ? new Date(ligne.fin) : null;
  const statut = String(ligne.statut || "inactif").toLowerCase();
  const actif =
    ["actif", "active", "premium"].includes(statut) && (!fin || fin.getTime() > Date.now());

  return { statut: ligne.statut, niveau: Number(ligne.niveau || 0), fin, actif };
}

/** Lance un paiement SumUp pour un niveau et renvoie l'URL à ouvrir. */
export async function creerPaiement(niveau) {
  const stockee = await sessionValide();
  if (!stockee || !stockee.access_token) {
    throw new Error("Connectez-vous avant de souscrire un abonnement.");
  }

  const response = await fetch("/api/checkout", {
    method: "POST",
    headers: {
      Authorization: `Bearer ${stockee.access_token}`,
      "Content-Type": "application/json"
    },
    body: JSON.stringify({ niveau })
  });

  const data = await response.json().catch(() => ({}));

  if (!response.ok || !data.url) {
    throw new Error(data.error || "Le paiement n'est pas disponible pour le moment.");
  }

  return data.url;
}

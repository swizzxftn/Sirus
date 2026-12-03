// Accès Supabase minimal (REST + Storage) pour l'administration en ligne.

import { CONFIG } from "./config.js";

const CLE_SESSION = "sirius.admin.session";

export function session() {
  try {
    const brut = localStorage.getItem(CLE_SESSION);
    return brut ? JSON.parse(brut) : null;
  } catch {
    return null;
  }
}

function ecrire(stockee) {
  if (stockee) localStorage.setItem(CLE_SESSION, JSON.stringify(stockee));
  else localStorage.removeItem(CLE_SESSION);
}

function jeton() {
  return session()?.access_token ?? CONFIG.supabaseAnonKey;
}

export async function requete(chemin, { method = "GET", body, entetes = {}, brut = false } = {}) {
  const headers = {
    apikey: CONFIG.supabaseAnonKey,
    Authorization: `Bearer ${jeton()}`,
    ...entetes
  };

  if (body !== undefined && !brut) headers["Content-Type"] = "application/json";

  const response = await fetch(`${CONFIG.supabaseUrl}${chemin}`, {
    method,
    headers,
    body: body === undefined ? undefined : brut ? body : JSON.stringify(body)
  });

  const texte = await response.text();
  let data = null;

  try {
    data = texte ? JSON.parse(texte) : null;
  } catch {
    data = texte;
  }

  if (!response.ok) {
    const message =
      (data && (data.message || data.error_description || data.msg || data.error)) ||
      `Erreur ${response.status}`;
    throw new Error(message);
  }

  return data;
}

export async function connexion(email, motDePasse) {
  const data = await requete("/auth/v1/token?grant_type=password", {
    method: "POST",
    body: { email: email.trim(), password: motDePasse }
  });

  const stockee = {
    access_token: data.access_token,
    refresh_token: data.refresh_token,
    expires_at: Date.now() + (Number(data.expires_in || 3600) - 60) * 1000,
    user_id: data.user?.id,
    email: data.user?.email || email
  };

  ecrire(stockee);
  return stockee;
}

export function deconnexion() {
  ecrire(null);
}

async function rafraichir() {
  const stockee = session();
  if (!stockee?.refresh_token) return null;

  try {
    const data = await requete("/auth/v1/token?grant_type=refresh_token", {
      method: "POST",
      body: { refresh_token: stockee.refresh_token }
    });

    const neuve = {
      access_token: data.access_token,
      refresh_token: data.refresh_token,
      expires_at: Date.now() + (Number(data.expires_in || 3600) - 60) * 1000,
      user_id: stockee.user_id || data.user?.id,
      email: stockee.email
    };

    ecrire(neuve);
    return neuve;
  } catch {
    ecrire(null);
    return null;
  }
}

export async function sessionValide() {
  let stockee = session();
  if (!stockee) return null;

  if (!stockee.expires_at || stockee.expires_at < Date.now())
    stockee = await rafraichir();

  return stockee;
}

/** Vrai si le compte connecté figure dans public.admins. */
export async function estAdministrateur() {
  const stockee = await sessionValide();
  if (!stockee?.user_id) return false;

  const lignes = await requete(
    `/rest/v1/admins?select=user_id&user_id=eq.${stockee.user_id}`
  );

  return Array.isArray(lignes) && lignes.length > 0;
}

export async function listerFiches() {
  return (
    (await requete(
      `/rest/v1/${CONFIG.table}?select=*&order=position.asc,created_at.desc`
    )) || []
  );
}

export async function enregistrerFiche(fiche) {
  await requete(`/rest/v1/${CONFIG.table}?on_conflict=id`, {
    method: "POST",
    body: [fiche],
    entetes: { Prefer: "resolution=merge-duplicates,return=minimal" }
  });
}

export async function supprimerFiche(id) {
  await requete(`/rest/v1/${CONFIG.table}?id=eq.${encodeURIComponent(id)}`, {
    method: "DELETE"
  });

  try {
    await requete(`/storage/v1/object/${CONFIG.bucket}`, {
      method: "DELETE",
      body: { prefixes: [`${id}/`] }
    });
  } catch {
    // Les fichiers peuvent déjà être absents : la fiche est supprimée quand même.
  }
}

/** Envoie un fichier dans le bucket et renvoie son URL publique. */
export async function televerser(chemin, fichier) {
  await requete(`/storage/v1/object/${CONFIG.bucket}/${chemin}`, {
    method: "POST",
    body: fichier,
    brut: true,
    entetes: {
      "Content-Type": fichier.type || "application/octet-stream",
      "x-upsert": "true"
    }
  });

  return `${CONFIG.supabaseUrl}/storage/v1/object/public/${CONFIG.bucket}/${chemin}`;
}

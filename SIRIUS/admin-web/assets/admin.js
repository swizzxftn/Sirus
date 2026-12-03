// Administration du catalogue SIRIUS, entièrement côté serveur (le navigateur
// parle directement à Supabase). Aucun exécutable à installer sur un poste.

import {
  connexion,
  deconnexion,
  sessionValide,
  session,
  estAdministrateur,
  listerFiches,
  enregistrerFiche,
  supprimerFiche,
  televerser
} from "./supabase.js";

const el = (id) => document.getElementById(id);

let fiches = [];
let ficheEnCours = null; // null = création

// ------------------------------------------------------------------ utilitaires

function toast(message, type = "") {
  const zone = el("toasts");
  const bulle = document.createElement("div");
  bulle.className = `toast ${type}`.trim();
  bulle.textContent = message;
  zone.appendChild(bulle);
  setTimeout(() => bulle.remove(), 4200);
}

function message(id, texte, erreur = false) {
  const zone = el(id);
  zone.hidden = !texte;
  zone.textContent = texte || "";
  zone.classList.toggle("is-error", Boolean(erreur));
}

function slugifier(texte) {
  return texte
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 60) || "fiche";
}

function extension(nom) {
  const point = nom.lastIndexOf(".");
  return point > 0 ? nom.slice(point).toLowerCase() : "";
}

function octets(valeur) {
  if (!valeur) return "";
  const unites = ["o", "Ko", "Mo", "Go", "To"];
  let taille = Number(valeur);
  let index = 0;
  while (taille >= 1024 && index < unites.length - 1) {
    taille /= 1024;
    index += 1;
  }
  return `${taille.toFixed(index === 0 ? 0 : 1)} ${unites[index]}`;
}

// ------------------------------------------------------------------ connexion

async function ouvrirSession() {
  const stockee = await sessionValide();
  if (!stockee) {
    afficherConnexion();
    return;
  }

  let admin = false;
  try {
    admin = await estAdministrateur();
  } catch (erreur) {
    message("message-connexion", erreur.message, true);
  }

  if (!admin) {
    afficherConnexion();
    message(
      "message-connexion",
      "Ce compte n'a pas les droits d'administration. Ajoutez-le à public.admins (voir le README).",
      true
    );
    return;
  }

  el("vue-connexion").classList.add("hidden");
  el("vue-admin").classList.remove("hidden");
  el("logout").classList.remove("hidden");
  el("who").textContent = stockee.email || "";

  await charger();
}

function afficherConnexion() {
  el("vue-connexion").classList.remove("hidden");
  el("vue-admin").classList.add("hidden");
  el("logout").classList.add("hidden");
  el("who").textContent = "";
}

el("form-connexion").addEventListener("submit", async (evenement) => {
  evenement.preventDefault();
  const bouton = el("bouton-connexion");
  bouton.disabled = true;
  bouton.textContent = "Connexion…";
  message("message-connexion", "");

  try {
    await connexion(el("email").value, el("motdepasse").value);
    el("motdepasse").value = "";
    await ouvrirSession();
  } catch (erreur) {
    message("message-connexion", erreur.message, true);
  } finally {
    bouton.disabled = false;
    bouton.textContent = "Se connecter";
  }
});

el("logout").addEventListener("click", () => {
  deconnexion();
  afficherConnexion();
  toast("Déconnecté.");
});

// ------------------------------------------------------------------ liste

async function charger() {
  try {
    fiches = await listerFiches();
  } catch (erreur) {
    toast(erreur.message, "err");
    return;
  }

  el("compteur").textContent = `${fiches.length} fiche(s) publiée(s)`;
  el("vide").classList.toggle("hidden", fiches.length > 0);

  const liste = el("liste");
  liste.innerHTML = "";

  for (const fiche of fiches) {
    const ligne = document.createElement("article");
    ligne.className = "row";

    ligne.innerHTML = `
      <div class="thumb">
        ${fiche.cover_url ? `<img src="${fiche.cover_url}" alt="" loading="lazy" />` : `<span>${(fiche.title || "?").slice(0, 2).toUpperCase()}</span>`}
      </div>
      <div class="row-main">
        <strong>${escapeHtml(fiche.title || "Sans titre")}</strong>
        <div class="muted">
          Niveau ${fiche.niveau || 1} · ${escapeHtml(fiche.category || "—")}
          ${fiche.featured ? " · à la une" : ""}
          ${fiche.torrent_url ? " · .torrent" : ""}
          ${fiche.file_url ? ` · ${octets(fiche.file_size_bytes)}` : ""}
        </div>
      </div>
      <div class="row-actions">
        <button class="btn btn-ghost small" data-modifier="${fiche.id}">Modifier</button>
      </div>
    `;

    liste.appendChild(ligne);
  }

  liste.querySelectorAll("[data-modifier]").forEach((bouton) => {
    bouton.addEventListener("click", () => {
      const fiche = fiches.find((f) => f.id === bouton.dataset.modifier);
      if (fiche) ouvrirEditeur(fiche);
    });
  });
}

function escapeHtml(texte) {
  return String(texte).replace(/[&<>"']/g, (c) =>
    ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c])
  );
}

el("rafraichir").addEventListener("click", () => charger());

// ------------------------------------------------------------------ éditeur

function reinitialiserEtats() {
  el("etat-torrent").textContent = "Aucun fichier choisi";
  el("etat-visuel").textContent = "Aucun fichier choisi";
  el("etat-fichier").textContent = "Aucun fichier choisi";
  el("f-torrent").value = "";
  el("f-visuel").value = "";
  el("f-fichier").value = "";
  message("message-editeur", "");
}

function ouvrirEditeur(fiche = null) {
  ficheEnCours = fiche;
  reinitialiserEtats();

  el("editeur-titre").textContent = fiche ? "Modifier la fiche" : "Nouvelle fiche";
  el("t-titre").value = fiche?.title ?? "";
  el("t-categorie").value = fiche?.category ?? "Jeu vidéo";
  el("t-description").value = fiche?.description ?? "";
  el("t-niveau").value = String(fiche?.niveau ?? 1);
  el("t-position").value = String(fiche?.position ?? fiches.length + 1);
  el("t-featured").checked = Boolean(fiche?.featured);

  el("supprimer").classList.toggle("hidden", !fiche);
  el("supprimer").dataset.id = fiche?.id ?? "";

  el("editeur").showModal();
}

el("nouvelle").addEventListener("click", () => ouvrirEditeur(null));
el("fermer").addEventListener("click", () => el("editeur").close());
el("annuler").addEventListener("click", () => el("editeur").close());

for (const [champ, etat] of [
  ["f-torrent", "etat-torrent"],
  ["f-visuel", "etat-visuel"],
  ["f-fichier", "etat-fichier"]
]) {
  el(champ).addEventListener("change", () => {
    const fichier = el(champ).files[0];
    el(etat).textContent = fichier ? `${fichier.name} · ${octets(fichier.size)}` : "Aucun fichier choisi";
  });
}

el("form-fiche").addEventListener("submit", async (evenement) => {
  evenement.preventDefault();

  const titre = el("t-titre").value.trim();
  if (!titre) {
    message("message-editeur", "Le titre est obligatoire.", true);
    return;
  }

  const sessionAdmin = session();
  if (!sessionAdmin) {
    message("message-editeur", "Session expirée : reconnectez-vous.", true);
    return;
  }

  const bouton = el("publier");
  bouton.disabled = true;
  bouton.textContent = "Publication…";
  message("message-editeur", "Préparation…");

  try {
    const id = ficheEnCours?.id || identifiantUnique(titre);
    const ligne = {
      id,
      title: titre,
      category: el("t-categorie").value.trim() || "Jeu vidéo",
      description: el("t-description").value.trim(),
      niveau: Number(el("t-niveau").value) || 1,
      position: Number(el("t-position").value) || 0,
      featured: el("t-featured").checked,
      cover_url: ficheEnCours?.cover_url ?? null,
      torrent_url: ficheEnCours?.torrent_url ?? null,
      file_url: ficheEnCours?.file_url ?? null,
      file_size_bytes: ficheEnCours?.file_size_bytes ?? null
    };

    const torrent = el("f-torrent").files[0];
    if (torrent) {
      message("message-editeur", "Envoi du .torrent…");
      ligne.torrent_url = await televerser(`${id}/source.torrent`, torrent);
    }

    const visuel = el("f-visuel").files[0];
    if (visuel) {
      message("message-editeur", "Envoi du visuel…");
      ligne.cover_url = await televerser(`${id}/cover${extension(visuel.name)}`, visuel);
    }

    const fichier = el("f-fichier").files[0];
    if (fichier) {
      message("message-editeur", "Envoi du fichier…");
      ligne.file_url = await televerser(`${id}/fichier${extension(fichier.name)}`, fichier);
      ligne.file_size_bytes = fichier.size;
    }

    if (!ligne.torrent_url && !ligne.file_url) {
      message(
        "message-editeur",
        "Ajoutez au moins un .torrent ou un fichier : sans source, l'installation est impossible.",
        true
      );
      return;
    }

    message("message-editeur", "Enregistrement de la fiche…");
    await enregistrerFiche(ligne);

    el("editeur").close();
    toast(ficheEnCours ? "Fiche mise à jour." : "Fiche publiée.", "ok");
    await charger();
  } catch (erreur) {
    message("message-editeur", erreur.message, true);
  } finally {
    bouton.disabled = false;
    bouton.textContent = "Publier";
  }
});

el("supprimer").addEventListener("click", async () => {
  const id = el("supprimer").dataset.id;
  if (!id) return;

  const confirme = window.confirm(
    "Supprimer cette fiche ?\n\nElle disparaîtra du catalogue en ligne : le client ne l'affichera plus."
  );
  if (!confirme) return;

  try {
    await supprimerFiche(id);
    el("editeur").close();
    toast("Fiche supprimée.", "ok");
    await charger();
  } catch (erreur) {
    message("message-editeur", erreur.message, true);
  }
});

/** Identifiant lisible et unique, dérivé du titre. */
function identifiantUnique(titre) {
  const base = slugifier(titre);
  let candidat = base;
  let suffixe = 2;

  while (fiches.some((f) => f.id === candidat)) {
    candidat = `${base}-${suffixe}`;
    suffixe += 1;
  }

  return candidat;
}

// ------------------------------------------------------------------ démarrage

ouvrirSession();

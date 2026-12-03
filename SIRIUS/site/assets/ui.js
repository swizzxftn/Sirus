// Petits utilitaires d'interface partagés par les pages.

import { sessionValide, abonnement } from "./auth.js";

export function toast(message, kind = "") {
  let stack = document.querySelector(".toast-stack");
  if (!stack) {
    stack = document.createElement("div");
    stack.className = "toast-stack";
    document.body.appendChild(stack);
  }

  const element = document.createElement("div");
  element.className = `toast ${kind}`.trim();
  element.textContent = message;
  stack.appendChild(element);

  setTimeout(() => {
    element.style.opacity = "0";
    element.style.transition = "opacity .3s ease";
    setTimeout(() => element.remove(), 320);
  }, 4200);
}

export function euro(valeur) {
  return `${Number(valeur).toFixed(2).replace(".", ",")} €`;
}

export function dateFr(date) {
  if (!date) return "—";
  return new Date(date).toLocaleDateString("fr-FR", {
    day: "2-digit",
    month: "long",
    year: "numeric"
  });
}

/** Surligne le lien de la page courante. */
export function marquerNavigation() {
  const page = document.body.dataset.page;
  document.querySelectorAll(".nav a").forEach((lien) => {
    if (lien.dataset.page === page) lien.classList.add("is-active");
  });
}

/** Met à jour le témoin de compte dans l'en-tête. */
export async function rafraichirEntete() {
  const zone = document.querySelector("[data-header-account]");
  if (!zone) return;

  const stockee = await sessionValide();
  const pastille = zone.querySelector(".dot");
  const texte = zone.querySelector("span:not(.dot)");

  zone.classList.toggle("is-live", Boolean(stockee));

  if (!stockee) {
    if (texte) texte.textContent = "Se connecter";
    zone.setAttribute("href", "compte.html");
    if (pastille) pastille.style.background = "";
    return;
  }

  const abo = await abonnement();
  if (texte) {
    texte.textContent = abo && abo.actif ? `Niveau ${abo.niveau}` : "Compte";
  }
  zone.setAttribute("href", "compte.html");
}

/** Remplit tous les éléments [data-niveau="n"] avec le prix correspondant. */
export function remplirPrix(prix) {
  document.querySelectorAll("[data-prix]").forEach((element) => {
    const niveau = Number(element.dataset.prix);
    if (prix[niveau]) element.textContent = euro(prix[niveau]);
  });
}

export async function initPage() {
  marquerNavigation();
  await rafraichirEntete();
}

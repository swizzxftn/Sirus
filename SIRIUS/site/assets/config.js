// Réglages du site — mêmes valeurs que l'application.
export const CONFIG = {
  supabaseUrl: "https://bihdcohcjnzdtfeisfwj.supabase.co",
  supabaseAnonKey:
    "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJpc3MiOiJzdXBhYmFzZSIsInJlZiI6ImJpaGRjb2hjam56ZHRmZWlzZndqIiwicm9sZSI6ImFub24iLCJpYXQiOjE3OTYyMTY1MTUsImV4cCI6MjExMTc5MjUxNX0.E3QoD6BDk738880VtZ-9U-2QpJqewtVJRGH8g08O1q0",

  // Dépôt et version publiée du client
  repo: "swizzxftn/SiriuS",
  release: "sirius-v1.0.0",

  // Prix affichés — doivent correspondre aux variables PRIX_NIVEAU_* du service
  prix: { 1: 4.99, 2: 9.99, 3: 14.99 },
  devise: "€",
  duree: "30 jours"
};

export const TIERS = {
  1: {
    nom: "Niveau 1",
    sousTitre: "Petits jeux",
    description: "Les contenus légers du catalogue, installés et lancés depuis SIRIUS.",
    avantages: ["Petits jeux", "Installation depuis l'accueil", "Lancement depuis la bibliothèque"]
  },
  2: {
    nom: "Niveau 2",
    sousTitre: "Petits et moyens jeux",
    description: "Le niveau 1 et les jeux de taille moyenne, sans changer d'application.",
    avantages: ["Tout le niveau 1", "Jeux de taille moyenne", "Mises à jour du client incluses"]
  },
  3: {
    nom: "Niveau 3",
    sousTitre: "Tous les jeux",
    description: "L'accès complet au catalogue, sans restriction de niveau.",
    avantages: ["Tout le niveau 2", "Accès complet au catalogue", "Nouveautés sans surcoût"]
  }
};

export function assetUrl(name) {
  return `https://github.com/${CONFIG.repo}/releases/download/${CONFIG.release}/${name}`;
}

export function releaseUrl() {
  return `https://github.com/${CONFIG.repo}/releases/tag/${CONFIG.release}`;
}

export function prixTexte(niveau) {
  const valeur = CONFIG.prix[niveau];
  return valeur ? `${valeur.toFixed(2).replace(".", ",")} ${CONFIG.devise}` : "—";
}

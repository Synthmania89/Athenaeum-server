import { SCENES } from '../components/SignInScene'

export type Field = [key: string, label: string, type: 'bool' | 'number' | 'text' | 'password' | 'select', help?: string, options?: [string, string][]]

/** The cards of the settings page, each with the name it answers to in the address and in the search. */
export const SETTINGS: { id: string; title: string; fields: Field[] }[] = [
  { id: 'general', title: 'Général', fields: [
    ['site.name', 'Nom du serveur', 'text', 'Affiché sur la page de connexion et dans l\u2019onglet du navigateur.'],
    ['site.url', 'Adresse du site', 'text', 'Celle que l\u2019on tape pour venir ici, avec https. Elle sert aux liens envoyés par courriel.'],
    ['updates.check', 'Dire quand une nouvelle version du serveur est sortie', 'bool', 'Le tableau de bord le demande à GitHub, deux fois par jour au plus. Rien n\u2019est envoyé, rien ne s\u2019installe tout seul.'],
  ] },
  { id: 'signin', title: 'Connexion', fields: [
    ['login.scene', 'Derrière la page de connexion', 'select', undefined, SCENES],
    ['login.quick', 'Connexion rapide avec un code', 'bool', 'Un appareil déjà connecté donne un code à taper sur le nouveau. Un code sert une fois et dure quelques minutes.'],
    ['login.showProfiles', 'Montrer les membres sur la page de connexion', 'bool', 'Chacun choisit son nom puis tape son mot de passe. Toute personne qui ouvre l\u2019adresse du serveur voit alors les noms et les photos.'],
    ['auth.portalUrl', 'Adresse d\u2019un portail de connexion (facultatif)', 'text', 'Ajoute un bouton « Se connecter par… » sur la page de connexion (authentification unique).'],
    ['auth.portalName', 'Nom du portail', 'text'],
  ] },
  { id: 'single', title: 'Compte unique (OpenID Connect)', fields: [
    ['oidc.on', 'Se connecter avec un compte unique', 'bool', 'Authentik, Keycloak, Authelia, Pocket ID et les autres. Adresse de retour à leur donner : …/api/auth/oidc/back'],
    ['oidc.create', 'Créer le compte à la première connexion', 'bool', 'Sinon, seuls ceux qui ont relié leur compte dans leur profil peuvent entrer.'],
    ['oidc.name', 'Nom sur le bouton', 'text'], ['oidc.issuer', 'Adresse du fournisseur (issuer)', 'text'], ['oidc.client', 'Identifiant de l\u2019application', 'text'], ['oidc.secret', 'Secret de l\u2019application', 'password'],
    ['oidc.adminGroup', 'Groupe des administrateurs (facultatif)', 'text', 'Ceux qui en font partie sont administrateurs ici.'],
    ['oidc.byName', 'Relier un compte d\u2019ici qui porte le même nom', 'bool', 'À n\u2019allumer que si personne ne peut choisir son nom chez le fournisseur. Jamais pour un administrateur.'],
  ] },
  { id: 'mail', title: 'Courriel', fields: [
    ['mail.host', 'Serveur (SMTP)', 'text', 'Pour un mot de passe oublié et pour envoyer un livre à une liseuse. Vide : rien n\u2019est envoyé.'], ['mail.from', 'Adresse de l\u2019expéditeur', 'text'],
    ['mail.port', 'Port', 'number'], ['mail.tls', 'Chiffrement', 'select', undefined, [['auto', 'Automatique'], ['ssl', 'Dès le début (465)'], ['none', 'Aucun (réseau de la maison)']]],
    ['mail.user', 'Nom d\u2019utilisateur', 'text'], ['mail.password', 'Mot de passe', 'password'], ['mail.maxMb', 'Pièce jointe la plus lourde (Mo)', 'number'],
  ] },
  { id: 'apps', title: 'Autres applications et podcasts', fields: [
    ['apps.others', 'Ouvrir la bibliothèque aux autres applications', 'bool', 'Mihon, KOReader et les lecteurs OPDS se connectent avec le nom et le mot de passe de chacun. Les adresses sont dans le profil.'],
    ['podcasts.hours', 'Chercher les nouveaux épisodes de podcasts toutes les (heures)', 'number'],
  ] },
  { id: 'scans', title: 'Scan', fields: [
    ['scan.intervalHours', 'Scan automatique toutes les (heures)', 'number'], ['scan.threads', 'Fichiers lus en parallèle', 'number'],
    ['scan.watchFolders', 'Surveiller les dossiers', 'bool', 'Un ajout ou une suppression déclenche un scan 60 s plus tard.'],
  ] },
  { id: 'images', title: 'Images et lecture', fields: [
    ['thumb.widths', 'Largeurs des vignettes (px)', 'text', 'Générées au scan, servies avec un cache d\u2019un an.'], ['thumb.quality', 'Qualité WebP des vignettes', 'number'],
    ['reader.pageQuality', 'Qualité des pages redimensionnées', 'number'], ['cache.pagesMaxGb', 'Cache des pages (Go)', 'number', 'Pages déjà prêtes : à la taille des écrans, ou sorties des archives et des PDF.'],
  ] },
]
/** How metadata behaves, on its own page. */
export const METADATA_FIELDS: Field[] = [
  ['metadata.autoAfterScan', 'Chercher après chaque scan', 'bool', 'Les nouvelles séries et les nouveaux livres sont identifiés automatiquement.'],
  ['metadata.autoMatchScore', 'Score minimal de correspondance automatique (50-100)', 'number', 'En dessous, l\u2019entrée reste à identifier à la main.'],
  ['metadata.aggregate', 'Compléter avec les sources de secours', 'bool', 'MangaDex donne le résumé français, AniList ajoute la bannière et la note.'],
  ['metadata.replaceCovers', 'Remplacer les couvertures des fichiers', 'bool', 'Sinon, seules les séries sans couverture en reçoivent une.'],
  ['metadata.updateTitle', 'Renommer les séries avec le titre du fournisseur', 'bool'],
  ['metadata.retryDays', 'Réessayer les non-identifiées après (jours)', 'number'],
]

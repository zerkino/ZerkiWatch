<div align="center">

# ZerkiWatch

**Débit réseau dans la barre des tâches Windows (réception / envoi, CPU, RAM, GPU) — plus un interrupteur Internet en un clic qui garde le réseau local (Plex, NAS…) et une télécommande iPhone.**

Gratuit et open source · Windows 10 / 11 · un seul fichier `.bat` · 6 langues

[English](README.md) · [Français](README.fr.md)

![Licence : MIT](https://img.shields.io/badge/licence-MIT-blue) ![Plateforme : Windows 10/11](https://img.shields.io/badge/plateforme-Windows%2010%2F11-0078d4) ![Langues](https://img.shields.io/badge/langues-EN%20FR%20ES%20DE%20IT%20PT-green) ![PR bienvenues](https://img.shields.io/badge/PR-bienvenues-brightgreen) [![Ko-fi](https://img.shields.io/badge/Ko--fi-soutenir-ff5e5b)](https://ko-fi.com/zerkino)

</div>

> ### 🤝 On cherche de l'aide — le projet est ouvert à tous
> ZerkiWatch est un projet jeune et ouvert : **toute contribution est la bienvenue**, même petite — corriger une faute, traduire l'application dans votre langue, la tester sur votre PC, signaler un bug, proposer une idée ou envoyer du code.
> Commencez par [CONTRIBUTING.md](CONTRIBUTING.md) — et si votre langue n'existe pas encore, [l'ajouter = un seul petit fichier texte](docs/TRANSLATING.md).

> ### 🆕 ZerkiWatch 8 — le même programme en vraie appli Windows (version d'essai)
> Une nouvelle version écrite en **C# avec WinUI 3** est à l'essai à côté du `.bat` décrit plus bas, qui ne disparaît pas. Elle a les fonctions du `.bat` (interrupteur Internet qui garde le réseau local, débit / CPU / RAM / GPU / disques en direct, consommation par programme, barre flottante, widget bureau, historique, alertes, raccourci clavier, télécommande iPhone, 6 langues, thèmes de couleur) avec un vrai installateur.
>
> ![ZerkiWatch 8, fenêtre d'accueil](docs/images/v8/home-fr.png)
>
> - **Télécharger :** [`ZerkiWatch-8-Setup.exe`](https://github.com/zerkino/ZerkiWatch/releases/download/v8.0.0-preview.1/ZerkiWatch-8-Setup.exe) depuis la [préversion v8.0.0-preview.1](https://github.com/zerkino/ZerkiWatch/releases/tag/v8.0.0-preview.1) (sans compte GitHub ; un zip sans installateur s'y trouve aussi). Chaque modification est aussi construite et essayée par GitHub Actions. Windows 10 (1809) ou 11, 64 bits.
> - **Plus lourd :** environ 64 Mo pour l'installateur (le runtime .NET est inclus, rien d'autre à installer), contre 500 Ko pour le script.
> - **Pas encore signé :** Windows SmartScreen affiche « éditeur inconnu » : *Informations complémentaires → Exécuter quand même*. Chaque build a un fichier SHA-256 et une attestation d'origine de build de GitHub.
> - **Un à la fois :** les deux versions utilisent les mêmes règles du pare-feu, le même port pour l'iPhone et le même dossier de réglages (`%APPDATA%\ZerkiWatch`, donc réglages et historique sont partagés). Quittez l'une avant de lancer l'autre.
> - **Ce qu'elle contient :** voir le [changelog](docs/CHANGELOG-v8.md) (anglais et français).
> - Code source dans [`app/`](app/), organisation dans [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

![Fenêtre principale](docs/images/window-fr.png)


## Ce que ça fait

ZerkiWatch affiche votre **débit Internet en direct (réception / envoi), le CPU, la RAM, le GPU et les disques dans la barre des tâches de Windows 10 / 11**, à côté de l'horloge, et montre quelles applications et quels services consomment votre bande passante. Il sert aussi d'**interrupteur Internet basé sur le pare-feu** qui laisse le réseau local fonctionner (Plex, NAS, imprimante, serveur multimédia…). Il bascule votre PC entre le mode **Internet** et le mode **Local uniquement** grâce aux règles du pare-feu Windows, et montre en direct ce que fait votre machine (débit, processeur, mémoire, carte graphique, disques, consommation par application et par service Windows).

### Couper / remettre Internet
- Un bouton (ou un raccourci clavier global) passe en **mode local** : Internet est bloqué, mais le réseau domestique (imprimante, NAS, serveur multimédia, téléphone…) reste joignable.
- Seules des règles du pare-feu Windows sont créées (groupe `ZerkiWatch-LocalOnly`). Rien n'est installé dans le système, et repasser en mode Internet les supprime.
- Tests de connexion intégrés (Internet, réseau local).

### Surveillance en direct
- **Débit** de réception et d'envoi avec courbe.
- **CPU**, **RAM**, **GPU** et mémoire vidéo.
- **Tous les disques** (espace utilisé et activité), vous choisissez ceux à afficher.
- **Applications et services Windows** qui utilisent le réseau, mesurés séparément (traçage ETW).

### Historique et classement
- Moyennes **par minute** du débit, du CPU, de la RAM et du GPU, gardées **7 jours**.
- Totaux par jour gardés sans limite (aujourd'hui, 7 derniers jours, par mois).
- **Top 10 des plus gros consommateurs** (applications et services) sur aujourd'hui, 7 jours et 30 jours.

![Historique](docs/images/history-fr.png)

### Débit dans la barre des tâches (barre flottante)
- Une petite **barre flottante** toujours visible (débit, CPU, RAM, GPU, disque) ; clic sur la pastille pour basculer.
- **Intégrer à la barre des tâches** place la barre à côté de l'horloge et la cache en plein écran.
- **Widget sur le bureau (déplaçable)** : menu clic droit → *Widget sur le bureau*. Une seconde barre, libre, que vous placez où vous voulez ; elle s'ajoute à la barre intégrée à la barre des tâches. Position mémorisée.
- Icône près de l'horloge, menu clic droit, lancement avec Windows.

![Barre flottante](docs/images/floating-bar-fr.png)
![Intégration à la barre des tâches](docs/images/taskbar-fr.png)

### Télécommande iPhone
Une page web sur le Wi-Fi de la maison (port `8765`), protégée par un mot de passe :
- bascule Internet / Local, débit, CPU, RAM, GPU, disques, historique et classement ;
- carte **Alimentation** : verrouiller, éteindre l'écran, veille, redémarrer, éteindre (confirmation et 30 s pour annuler) ;
- **installable sur l'écran d'accueil** (plein écran, icône) ;
- points d'accès texte pour l'app **Raccourcis** d'Apple.

<p align="center"><img src="docs/images/iphone-fr.png" width="320" alt="Page iPhone"></p>

### Langues
English, Français, Español, Deutsch, Italiano, Português. La langue suit Windows par défaut et se change depuis le menu de l'icône (**Langue**). La page iPhone utilise la même langue. **Ajouter une langue = ajouter un fichier texte** → [docs/TRANSLATING.md](docs/TRANSLATING.md).

## Installation

### Recommandé : installateur ou zip portable (depuis la [dernière version](../../releases/latest))
- **`ZerkiWatch-Setup.exe`** : un installateur Windows classique (Program Files, menu Démarrer, raccourci optionnel, désinstallation propre dans *Applications*).
- **`ZerkiWatch-windows.zip`** : portable. Décompressez où vous voulez, lancez `ZerkiWatch.exe` (un petit lanceur qui démarre le `ZerkiWatch.bat` lisible placé à côté).

**Vérifier ce que vous téléchargez** (gratuit, sans faire confiance à l'aveugle) :
- Chaque fichier est construit par GitHub Actions à partir du code de ce dépôt et porte une attestation de build signée. Avec la [CLI GitHub](https://cli.github.com) : `gh attestation verify ZerkiWatch-Setup.exe --repo zerkino/ZerkiWatch` (idem pour le zip).
- `SHA256.txt` donne l'empreinte SHA-256 de chaque fichier : comparez avec `Get-FileHash <fichier>` dans PowerShell.
- Les fichiers ne sont pas signés par un certificat de code (payant) : Windows SmartScreen peut donc avertir au premier lancement, choisissez *Informations complémentaires, Exécuter quand même*. Le programme est un script lisible, rien n'est caché dans l'exe.

### Option 1 : lancer directement
1. Téléchargez `ZerkiWatch.bat` (et `ZerkiWatch.ico` pour l'icône).
2. Double-clic et acceptez la fenêtre administrateur (nécessaire pour modifier le pare-feu).

> Windows peut afficher un avertissement SmartScreen pour un `.bat` téléchargé : tout le code est lisible dans le fichier, c'est le but du projet.

### Option 2 : installer
Mettez `Installer.bat` à côté de `ZerkiWatch.bat` (ou `ZerkiWatch.exe`), double-clic puis **1 – Installer** : copie dans `Program Files\ZerkiWatch`, raccourcis bureau et menu Démarrer, lancement automatique optionnel, désinstallation propre (**2 – Désinstaller**, qui remet aussi Internet).

### Option 3 : fabriquer un `.exe` soi-même (facultatif)
Lancez `Build-EXE.bat` (Internet requis une fois pour télécharger l'outil gratuit [PS2EXE](https://github.com/MScholtes/PS2EXE)). Le `ZerkiWatch.exe` des releases n'est **pas** fabriqué ainsi : c'est un petit lanceur (`tools/launcher`) qui démarre le `ZerkiWatch.bat` lisible placé à côté. Un `.exe` PS2EXE embarque tout le script et est souvent signalé à tort par Windows Defender.

### Mise à jour depuis « Mode réseau »
ZerkiWatch est le nouveau nom de *Mode réseau*. Au premier lancement, il **récupère vos réglages et votre historique** depuis `%APPDATA%\ModeReseau`, reconnaît les anciennes règles du pare-feu (elles sont remplacées au prochain changement de mode) et renomme l'ancienne tâche de lancement avec Windows. Supprimez ensuite l'ancien `Mode-Reseau.bat`.

## Utiliser la télécommande iPhone
1. L'adresse (`https://192.168.x.x:8765`) et le mot de passe sont affichés en bas de la fenêtre principale (menu de l'icône → *Télécommande iPhone…* pour les lire ou les changer).
2. Ouvrez l'adresse dans Safari et saisissez le mot de passe.
3. Partager → **Sur l'écran d'accueil**.

Le mot de passe par défaut est **aléatoire** (6 chiffres, généré au premier lancement, stocké dans `%APPDATA%\ZerkiWatch\password.txt`). Changez-le depuis le menu de l'icône : *Télécommande iPhone…*. Le lien en bas de la page web ne fait que mémoriser le mot de passe dans le téléphone, il ne change pas celui du PC.

### Certificat HTTPS sur l'iPhone (une seule fois)
ZerkiWatch crée sa propre autorité locale (`ZerkiWatch Local CA`, dans le magasin de certificats Windows de votre PC) et un certificat serveur pour l'IP locale du PC. Pour que l'iPhone lui fasse confiance :
1. Sur le PC : menu de l'icône → *Télécommande iPhone…* → **Certificat iPhone**. Le fichier public `ZerkiWatch-CA.cer` est enregistré sur le Bureau et l'empreinte SHA-256 est affichée.
2. Scannez le **QR code** affiché dans cette fenêtre avec l'appareil photo de l'iPhone, ou envoyez le fichier à l'iPhone (AirDrop, mail, iCloud Drive), ou ouvrez `https://<adresse du PC>:8765/ca.cer` dans Safari (acceptez l'avertissement unique : seul le certificat public est téléchargé) puis *Autoriser*.
3. iPhone : **Réglages → Profil téléchargé → Installer**.
4. iPhone : **Réglages → Général → Informations → Réglages des certificats de confiance** → activez **ZerkiWatch Local CA**.
5. Comparez l'empreinte SHA-256 des détails du certificat avec celle affichée sur le PC.

La clé privée ne quitte jamais le PC. Si l'IP du PC change, ZerkiWatch réémet le certificat serveur au démarrage suivant ; l'iPhone continue de lui faire confiance. Si le certificat ne peut pas être configuré, la télécommande ne démarre **pas** (pas de repli en HTTP) et la raison s'affiche dans la fenêtre principale. Après le passage depuis HTTP, ressaisissez le mot de passe une fois dans Safari et réajoutez l'icône sur l'écran d'accueil.
| Action | Requête |
|---|---|
| État en une ligne | `GET /api/short` + en-tête `X-Pin: <mot de passe>` (option `&f=state`, `speed`, `cpu` ou `ram`) |
| Basculer Internet / Local | `GET` ou `POST /api/toggle` + en-tête `X-Pin: <mot de passe>` |

Dans l'app Raccourcis : **Obtenir le contenu de l'URL**, puis **Afficher le résultat** ou **Afficher la notification**.

### API (protégée par l'en-tête `X-Pin` — le mot de passe n'est jamais accepté dans l'URL)
Voir le tableau dans le [README anglais](README.md#api-protected-by-x-pin-header-or-pin). Après 5 mots de passe erronés, l'accès est bloqué 60 secondes.

## Données enregistrées
Tout est dans `%APPDATA%\ZerkiWatch` : `history.csv` (moyennes par minute, 7 jours), `totals.csv` (octets par jour), `apps.csv` (par application et par jour, 35 jours), `config.txt` (réglages, langue), `password.txt` (mot de passe iPhone), `log.txt` (journal, rotation à 400 Ko).

## Limites et sécurité
- **Windows 10/11 uniquement**, pare-feu Windows actif, droits administrateur requis.
- La page iPhone est servie en **HTTPS sur votre réseau local**, avec une autorité de certification locale créée sur votre PC. N'exposez jamais le port sur Internet (pas de redirection de port).
- Le mode local autorise les adresses privées (10.x, 172.16–31.x, 192.168.x, lien-local) ; un VPN ou un service passant par une adresse privée peut rester joignable.
- Sous Windows 11, la barre « intégrée » est une fenêtre posée sur la barre des tâches : elle peut recouvrir des icônes sur un écran étroit.
- La mesure par application utilise le traçage réseau de Windows (ETW) et reste active en arrière-plan ; un interrupteur du menu la coupe.
- **État : début de projet.** Il a été développé pas à pas et surtout testé par son auteur ; attendez-vous à des aspérités sur d'autres configurations — [ouvrez un ticket](../../issues).

Problème de sécurité : voir [SECURITY.md](SECURITY.md).

## Soutenir le projet
ZerkiWatch est gratuit et le restera. S'il vous est utile, vous pouvez [m'offrir un café sur Ko-fi ☕](https://ko-fi.com/zerkino) — ce n'est jamais obligatoire, et contribuer par du code, des traductions ou des signalements de bugs aide tout autant.

## Contribuer
Tout le monde est le bienvenu, débutants compris. Lisez [CONTRIBUTING.md](CONTRIBUTING.md). Pour aider : **traduire**, **tester**, **signaler des bugs**, **partager de vraies captures**, **améliorer le code ou la doc**, **relire la sécurité**.

## Licence
[MIT](LICENSE) — libre d'utilisation, de modification et de partage.

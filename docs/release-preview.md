**ZerkiWatch 8, first preview.** The new ZerkiWatch, rewritten from scratch as a native Windows app (C#, WinUI 3, .NET 10) with its own installer. Same idea as before: cut or restore Internet with one click while your local network keeps working, and watch speed, processor, memory, graphics card and disks live.

**The PowerShell version (ZerkiWatch 7, `ZerkiWatch.bat`) stays the stable one and is not touched.** Both can be installed side by side, and the update check of the PowerShell version ignores this pre-release.

**ZerkiWatch 8, première préversion.** La nouvelle version de ZerkiWatch, réécrite de zéro en application Windows native (C#, WinUI 3, .NET 10), avec son propre installateur. Même idée qu'avant : couper ou rétablir Internet en un clic pendant que le réseau local continue de fonctionner, et suivre en direct le débit, le processeur, la mémoire, la carte graphique et les disques.

**La version PowerShell (ZerkiWatch 7, `ZerkiWatch.bat`) reste la version stable et n'est pas touchée.** Les deux peuvent être installées côte à côte, et la vérification de mises à jour de la version PowerShell ignore cette préversion.

![ZerkiWatch 8, home window / fenêtre d'accueil](https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/home-en.png)

### Floating bar, desktop widget and alert · Barre flottante, widget et alerte

![Floating bar with Internet on and cut, and the alert notice / Barre flottante avec Internet actif puis coupé, et la notice d'alerte](https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/floating-bar.png)

![Desktop widget with Internet on and cut / Widget de bureau avec Internet actif puis coupé](https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/widget.png)

### Seven color themes · Sept thèmes de couleurs

Automatic (follows Windows), light (beta), dark, midnight blue, violet, green, gray. Shown here: dark, light, midnight blue / violet, green, gray. · Automatique (suit Windows), clair (bêta), sombre, bleu nuit, violet, vert, gris. Ici : sombre, clair, bleu nuit / violet, vert, gris.

![The color themes / Les thèmes de couleurs](https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/themes.png)

*All the screenshots on this page were taken by the automated tests on a Windows machine, with invented demo data (the word DEMO in the title bar). The floating bar, the widget and the alert are shown in French here; the program speaks 6 languages. · Toutes les captures de cette page viennent des tests automatiques sur un ordinateur Windows, avec des chiffres de démonstration inventés (mention DEMO dans la barre de titre). La barre, le widget et l'alerte sont montrés en français ; le programme existe en 6 langues.*

---

# English

### Try it
1. **Quit the old ZerkiWatch first** (right-click its icon near the clock, *Quit*): both versions use the same Internet switch and the same port for the iPhone.
2. Download **`ZerkiWatch-8-Setup.exe`** below and double-click it. The program is not signed yet, so Windows may say "unknown publisher": click *More info*, then *Run anyway*. It installs over a previous preview if there is one.
3. Start **ZerkiWatch 8** from the Start menu. A welcome window asks four quick questions (language, start with Windows, floating bar, desktop widget).

No installer wanted? Unzip `ZerkiWatch-8-win-x64.zip` and run `ZerkiWatch.exe` (Windows asks for administrator rights: they are needed to change the firewall).

Uninstall: Windows *Settings > Apps*. Internet is put back and what the program added to Windows is removed. Your settings and history stay in `%APPDATA%\ZerkiWatch`, shared with the PowerShell version.

Needs Windows 10 (version 1809 or later) or Windows 11, 64-bit. Nothing else to install: the .NET runtime is included.

<table>
<tr>
<td width="50%"><img alt="Performance tab" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/performance-en.png"><br><sub><b>Performance</b>: processor, memory, graphics card, disks</sub></td>
<td width="50%"><img alt="History tab" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/history-en.png"><br><sub><b>History</b>: 1 h, 24 h, 7 days, totals, ranking of programs</sub></td>
</tr>
<tr>
<td width="50%"><img alt="iPhone remote tab" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/iphone-en.png"><br><sub><b>iPhone remote</b>: two QR codes, password</sub></td>
<td width="50%"><img alt="Settings tab" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/settings-en.png"><br><sub><b>Settings</b>: floating bar with live preview, widget, alerts, theme…</sub></td>
</tr>
</table>

### Changelog: 8.0.0-preview.1 (first preview)

**Home**
- Big round switch: cuts Internet and keeps the local network (box, NAS, printer, media server…), restores it with one click.
- Timed cut (15 min, 30 min, 1 h, until tomorrow 7:00) with automatic return and a button to cancel it.
- Live download and upload speeds with curves, usage per program and per Windows service, connection check (Internet reachable, local network reachable) with a *Retest* button.

**Performance**
- Processor, memory, graphics card (load and video memory) and disks (space, activity, read and write speeds), with live curves from the first second.

**History**
- Curves over 1 h, 24 h and 7 days with a hover window; today, yesterday, last 7 days, last 6 months; ranking of the biggest consumers (programs and services).
- Recorded in the same files as the PowerShell version (`history.csv`, `totals.csv`, `apps.csv`), so nothing is lost when you switch.

**iPhone remote**
- Small secure web server on your home network: password with lockout after wrong tries, two QR codes (certificate, then the page), page in 6 languages with the switch, timed cut, power buttons, history and ranking.
- Reuses the local certificate authority of the PowerShell version: an iPhone that already trusts it keeps working.

**Floating bar, desktop widget and alert**
- Floating bar: pills with curves and meters, live tooltips, right-click menu, snaps to the screen edges, Ctrl + wheel to resize, slim one-line style, steps aside for full-screen apps. It can also be built into the taskbar, next to the clock.
- Desktop widget: a dial that follows the speed (click to cut or restore Internet) and four boxes with curves and meters, own size and place.
- Alert notice of its own (amber dot, stays under the mouse, click opens the window) instead of the Windows bubble.

**Everywhere**
- Icon near the clock with its menu, start with Windows, hidden start, alerts (traffic above a limit, Internet cut for too long).
- Keyboard shortcut that cuts or restores Internet from anywhere (Ctrl+Alt+N by default, four combinations, a notice when another program already holds it).
- Welcome window at the first start (reopened from the menu near the clock).
- Seven color themes; the program restarts by itself to apply the one you pick.
- 6 languages (French, English, German, Spanish, Italian, Portuguese); names for screen readers on the controls.
- *About* card with an optional check for new versions: it reads the GitHub releases and downloads nothing.
- Switch for the continuous per-program totals (turn it off to stop recording).

**Installer**
- One `ZerkiWatch-8-Setup.exe` (Inno Setup): installs, updates over a running program and uninstalls cleanly. `SHA256-app.txt` has the checksums.

### Good to know
- **Heavier:** about 64 MB for the installer and 90 MB for the zip (240 MB once installed), against 500 KB for the PowerShell script, because the .NET runtime is included.
- **Not signed yet:** Windows SmartScreen says "unknown publisher". Every build is made by GitHub Actions and comes with a build-provenance attestation: `gh attestation verify ZerkiWatch-8-Setup.exe --repo zerkino/ZerkiWatch`. The source code is in [`app/`](https://github.com/zerkino/ZerkiWatch/tree/main/app).
- **One at a time:** both versions share the same firewall rules, the same port for the iPhone (8765), the same settings folder and the same start-with-Windows entry. Quit one before starting the other.
- **Checked on a real Windows machine, not on every PC:** every change is built and tried by GitHub Actions: 735 unit tests, screenshots of every screen and every theme, the iPhone remote driven by a real browser, the installer (install, update while running, start, uninstall). Found a problem? [Open an issue](https://github.com/zerkino/ZerkiWatch/issues).

---

# Français

### L'essayer
1. **Quittez d'abord l'ancien ZerkiWatch** (clic droit sur son icône près de l'horloge, *Quitter*) : les deux versions utilisent le même interrupteur Internet et le même port pour l'iPhone.
2. Téléchargez **`ZerkiWatch-8-Setup.exe`** ci-dessous et double-cliquez dessus. Le programme n'est pas encore signé : Windows peut dire « éditeur inconnu », cliquez sur *Informations complémentaires* puis *Exécuter quand même*. Il s'installe par-dessus une préversion précédente s'il y en a une.
3. Lancez **ZerkiWatch 8** depuis le menu Démarrer. Une fenêtre de bienvenue pose quatre questions rapides (langue, lancement avec Windows, barre flottante, widget de bureau).

Pas d'installateur ? Décompressez `ZerkiWatch-8-win-x64.zip` et lancez `ZerkiWatch.exe` (Windows demande les droits d'administrateur : ils servent à modifier le pare-feu).

Désinstaller : *Paramètres de Windows > Applications*. Internet est remis et ce que le programme avait ajouté à Windows est retiré. Vos réglages et votre historique restent dans `%APPDATA%\ZerkiWatch`, partagés avec la version PowerShell.

Il faut Windows 10 (version 1809 ou plus récente) ou Windows 11, en 64 bits. Rien d'autre à installer : le moteur .NET est inclus.

<table>
<tr>
<td width="50%"><img alt="Onglet Local uniquement" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/cut-fr.png"><br><sub><b>Accueil, Internet coupé</b> : « Local uniquement », avec retour automatique</sub></td>
<td width="50%"><img alt="Onglet Performances" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/performance-fr.png"><br><sub><b>Performances</b> : processeur, mémoire, carte graphique, disques</sub></td>
</tr>
<tr>
<td width="50%"><img alt="Onglet Historique, 7 jours" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/history-fr.png"><br><sub><b>Historique</b> : 1 h, 24 h, 7 jours</sub></td>
<td width="50%"><img alt="Onglet Historique, totaux et classement" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/totals-fr.png"><br><sub><b>Historique</b> : totaux par jour et par mois, gros consommateurs</sub></td>
</tr>
<tr>
<td width="50%"><img alt="Onglet iPhone" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/iphone-fr.png"><br><sub><b>Télécommande iPhone</b> : deux QR codes, mot de passe</sub></td>
<td width="50%"><img alt="Onglet Réglages" src="https://raw.githubusercontent.com/zerkino/ZerkiWatch/2bcb64d5254093ed87d4795c1c93c9d60b5822f5/docs/images/v8/settings-fr.png"><br><sub><b>Réglages</b> : barre flottante avec aperçu en direct, widget, alertes, thème…</sub></td>
</tr>
</table>

### Changelog : 8.0.0-preview.1 (première préversion)

**Accueil**
- Grand interrupteur rond : coupe Internet et garde le réseau local (box, NAS, imprimante, serveur multimédia…), le rétablit en un clic.
- Coupure minutée (15 min, 30 min, 1 h, jusqu'à demain 7 h) avec retour automatique et un bouton pour l'annuler.
- Débits reçu et envoyé en direct avec courbes, consommation par programme et par service Windows, test de connexion (Internet joignable, réseau local joignable) avec un bouton *Retester*.

**Performances**
- Processeur, mémoire, carte graphique (charge et mémoire vidéo) et disques (espace, activité, vitesses de lecture et d'écriture), avec des courbes en direct dès la première seconde.

**Historique**
- Courbes sur 1 h, 24 h et 7 jours avec une fenêtre au survol ; aujourd'hui, hier, 7 derniers jours, 6 derniers mois ; classement des plus gros consommateurs (programmes et services).
- Enregistré dans les mêmes fichiers que la version PowerShell (`history.csv`, `totals.csv`, `apps.csv`) : rien n'est perdu quand on change de version.

**Télécommande iPhone**
- Petit serveur web sécurisé sur votre réseau local : mot de passe avec blocage après plusieurs erreurs, deux QR codes (certificat, puis la page), page en 6 langues avec l'interrupteur, la coupure minutée, les boutons d'alimentation, l'historique et le classement.
- Réutilise l'autorité de certification locale de la version PowerShell : un iPhone qui lui fait déjà confiance continue de fonctionner.

**Barre flottante, widget de bureau et alerte**
- Barre flottante : pastilles avec courbes et jauges, bulles d'info en direct, menu clic droit, aimantation aux bords de l'écran, Ctrl + molette pour la taille, style fin sur une ligne, s'écarte devant les applications plein écran. Elle peut aussi être intégrée à la barre des tâches, à côté de l'horloge.
- Widget de bureau : un cadran qui suit le débit (un clic coupe ou rétablit Internet) et quatre cases avec courbes et jauges, taille et place au choix.
- Notice d'alerte à elle (pastille ambre, reste sous la souris, un clic ouvre la fenêtre) à la place de la bulle de Windows.

**Partout**
- Icône près de l'horloge avec son menu, lancement avec Windows, démarrage caché, alertes (débit au-dessus d'une limite, Internet coupé trop longtemps).
- Raccourci clavier qui coupe ou rétablit Internet de n'importe où (Ctrl+Alt+N par défaut, quatre combinaisons, avertissement si un autre programme l'utilise déjà).
- Fenêtre de bienvenue au premier lancement (rouverte depuis le menu près de l'horloge).
- Sept thèmes de couleurs ; le programme redémarre tout seul pour appliquer celui que vous choisissez.
- 6 langues (français, anglais, allemand, espagnol, italien, portugais) ; noms pour les lecteurs d'écran sur les commandes.
- Carte *À propos* avec une vérification facultative des nouvelles versions : elle lit les versions publiées sur GitHub et ne télécharge rien.
- Interrupteur des totaux continus par programme (désactivez-le pour arrêter l'enregistrement).

**Installateur**
- Un seul `ZerkiWatch-8-Setup.exe` (Inno Setup) : installe, met à jour par-dessus un programme en marche et désinstalle proprement. `SHA256-app.txt` contient les empreintes.

### À savoir
- **Plus lourd :** environ 64 Mo pour l'installateur et 90 Mo pour le zip (240 Mo une fois installé), contre 500 Ko pour le script PowerShell, car le moteur .NET est inclus.
- **Pas encore signé :** Windows SmartScreen dit « éditeur inconnu ». Chaque version est fabriquée par GitHub Actions et accompagnée d'une attestation de provenance : `gh attestation verify ZerkiWatch-8-Setup.exe --repo zerkino/ZerkiWatch`. Le code source est dans [`app/`](https://github.com/zerkino/ZerkiWatch/tree/main/app).
- **Une seule à la fois :** les deux versions partagent les mêmes règles de pare-feu, le même port pour l'iPhone (8765), le même dossier de réglages et la même entrée de lancement avec Windows. Quittez l'une avant de lancer l'autre.
- **Vérifié sur un vrai ordinateur Windows, pas sur tous les PC :** chaque modification est fabriquée et essayée par GitHub Actions : 735 tests unitaires, captures de chaque écran et de chaque thème, télécommande iPhone pilotée par un vrai navigateur, installateur (installation, mise à jour en cours d'utilisation, lancement, désinstallation). Un problème ? [Ouvrez un ticket](https://github.com/zerkino/ZerkiWatch/issues).

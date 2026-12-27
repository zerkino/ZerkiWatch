# Changelog: ZerkiWatch 8 (C# / WinUI 3)

This file is the changelog of the new native version. The PowerShell version (`ZerkiWatch.bat`) keeps its own release notes on the [releases page](https://github.com/zerkino/ZerkiWatch/releases). · Ce fichier est le changelog de la nouvelle version native. La version PowerShell (`ZerkiWatch.bat`) garde ses propres notes sur la [page des versions](https://github.com/zerkino/ZerkiWatch/releases).

## 8.0.0-preview.1: first preview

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

## 8.0.0-preview.1 : première préversion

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

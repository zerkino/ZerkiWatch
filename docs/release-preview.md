**Preview of the new ZerkiWatch, written in C# with WinUI 3.** The PowerShell version (`ZerkiWatch.bat`) stays the stable one and is not touched: both can be installed side by side.

### Try it
1. Quit the old ZerkiWatch first (right-click its icon near the clock, *Quit*): both use the same Internet switch and the same port for the iPhone.
2. Download **`ZerkiWatch-8-Setup.exe`** below and double-click it. The program is not signed yet, so Windows may say "unknown publisher": click *More info*, then *Run anyway*.
3. Start **ZerkiWatch 8** from the Start menu.

Uninstall: Windows *Settings > Apps* (or the Start menu entry). It puts Internet back and removes what it added to Windows. Your history and settings are kept: they live in `%APPDATA%\ZerkiWatch`, shared with the PowerShell version.

### What is in it
Cut / restore Internet (the local network stays), timed cut, live speed, CPU, memory, graphics card and disks, usage per program and per service, floating bar (it can be built into the taskbar, next to the clock), desktop widget, tray icon, history (day, month, ranking), alerts, keyboard shortcut (Ctrl+Alt+N by default), iPhone remote (HTTPS, password, QR codes, the certificate of the PowerShell version is reused), welcome window at the first start, seven color themes (automatic, light, dark, midnight blue, violet, green, gray; the program restarts by itself to apply the one you pick), "About" card with an optional check for new versions (nothing is downloaded), 6 languages.

### Not in this preview yet
A signature for the installer (hence the Windows warning above). The light theme is still marked "beta", like in the PowerShell version. Tell me what is missing or wrong by opening an issue.

### Checked
Every push is built and tried on a real Windows machine by GitHub Actions: unit tests, screenshots of every screen and every theme, the iPhone remote driven by a real browser, and this installer (install, update while the program runs, start, uninstall). It was not tried on every PC yet. `SHA256-app.txt` has the checksums; the build provenance is attested by GitHub.

---

**Version d'essai de la nouvelle appli ZerkiWatch, écrite en C# avec WinUI 3.** La version PowerShell (`ZerkiWatch.bat`) reste la version stable et n'est pas touchée : les deux peuvent être installées côte à côte.

### L'essayer
1. Quittez d'abord l'ancien ZerkiWatch (clic droit sur son icône près de l'horloge, *Quitter*) : les deux utilisent le même interrupteur Internet et le même port pour l'iPhone.
2. Téléchargez **`ZerkiWatch-8-Setup.exe`** ci-dessous et double-cliquez dessus. Le programme n'est pas encore signé : Windows peut dire « éditeur inconnu », cliquez sur *Informations complémentaires* puis *Exécuter quand même*.
3. Lancez **ZerkiWatch 8** depuis le menu Démarrer.

Désinstaller : *Paramètres de Windows > Applications* (ou l'entrée du menu Démarrer). Internet est remis et ce que le programme avait ajouté à Windows est retiré. Votre historique et vos réglages sont conservés (`%APPDATA%\ZerkiWatch`, partagé avec la version PowerShell).

### Ce qu'elle contient
Couper / rétablir Internet (le réseau local reste), coupure minutée, débit, processeur, mémoire, carte graphique et disques en direct, consommation par programme et par service, barre flottante (elle peut être intégrée à la barre des tâches, à côté de l'horloge), widget de bureau, icône près de l'horloge, historique (jour, mois, classement), alertes, raccourci clavier (Ctrl+Alt+N par défaut), télécommande iPhone (HTTPS, mot de passe, QR codes, le certificat de la version PowerShell est réutilisé), fenêtre de bienvenue au premier lancement, sept thèmes de couleurs (automatique, clair, sombre, bleu nuit, violet, vert, gris ; le programme redémarre tout seul pour appliquer celui que vous choisissez), carte « À propos » avec une vérification facultative des nouvelles versions (rien n'est téléchargé), 6 langues.

### Pas encore dans cette version d'essai
La signature de l'installateur (d'où l'avertissement de Windows ci-dessus). Le thème clair est encore marqué « bêta », comme dans la version PowerShell. Dites-moi ce qui manque ou ne va pas en ouvrant un ticket.

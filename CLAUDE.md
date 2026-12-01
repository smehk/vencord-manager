# CLAUDE.md — Projet VC

Projet de personnalisation de Discord via **Vencord** : plugins utilisateurs maison et **Vencord Manager**, une application Windows qui compile Vencord depuis les sources et l'applique à Discord. Le projet a d'abord été développé avec OpenAI Codex. On le reprend ici tel quel : pas de réécriture.

Langue du projet : **français** (README, messages de commit, libellés des réglages, interface).

## Structure du dossier

```
vc/                          Dépôt Git → smehk/vencord-manager, auteur smehk
├── launcher/                Code source de Vencord Manager (C# / WPF, .NET Framework 4.x)
│   ├── Launcher.cs          Fenêtre, préférences, état global (classe partielle Launcher)
│   ├── Launcher.xaml        Interface (embarquée comme ressource)
│   ├── Operations.cs        Outils git/node/pnpm, build, install, inject/uninject, stash
│   ├── FirstSetup.cs        Premier lancement : clone https://github.com/Vendicated/Vencord.git
│   ├── Workspace.cs         Choix du checkout, détection des éditions Discord, scan des userplugins
│   ├── PluginImport.cs      Import d'un plugin dans src/userplugins (staging, archivage .vencord-disabled-*)
│   ├── DiscordOperations.cs Patch/dépatch via VencordInstallerCli.exe
│   ├── GitOperations.cs     Mise à jour du checkout, restauration
│   ├── AppUpdates.cs        Auto-mise à jour depuis les releases GitHub smehk/vencord-manager-downloads
│   ├── Words.cs             Traductions (fr par défaut, plusieurs langues dont ar)
│   ├── Appearance.cs, AccentPicker.cs, Console*.cs, ActionIcons.cs, InteractiveWordmark.cs, UiverseControls.cs
│   ├── AssemblyInfo.cs      Numéro de version (à incrémenter avant chaque publication)
│   ├── Build.ps1            Compilation avec csc.exe du framework Windows (pas de .csproj)
│   └── Effects/             Effets visuels React (react-bits, ogl) bundlés par esbuild
│                            en un seul scene.html, affichés via WebView2 (sdk/ = DLL WebView2)
├── docs/                    Images du README
├── installer/               Script Inno Setup (VencordManager.iss) de l'installateur
├── tests/                   Tests de fumée : faux client Discord (DiscordFixture.cs) + SmokeTests.cs
│   └── Run.ps1              Compile l'exe puis lance 4 scénarios
├── vencord-userplugins/     Dépôt Git séparé → https://github.com/smehk/vencord-userplugins (GPL-3.0)
├── work/                    Brouillons, ignoré par Git (/work/ dans .gitignore)
│   ├── LISEZ-MOI.txt        Guide du dossier (pour un débutant)
│   ├── vencord-manager-downloads/  Dépôt Git → smehk/vencord-manager-downloads (releases de l'exe). Ne pas déplacer ni renommer.
│   ├── plugins/             Plugins en travail
│   │   ├── notify/, lastOnline/, autoWatch/  Anciennes versions de travail (avec original.tsx)
│   │   ├── sevenBess/       Plugin « 7bess » (auteur 0fau) : en cours, pas encore publié
│   │   └── tests/           test-*.cjs : scripts de test Node (à lancer depuis la racine de vc)
│   └── outils/              build-only.cmd (compile sans tester), build-emoji-lite.ps1
├── VencordManager.exe       Build courant (ignoré par Git)
├── Tester Vencord Manager.cmd   → tests/Run.ps1
└── Préparer une mise à jour.cmd → Build.ps1 vers work/vencord-manager-downloads/
```

**Le checkout Vencord n'est pas dans ce dossier.** Par défaut, le Manager l'utilise dans `Documents\Vencord` (modifiable dans l'interface). Les préférences sont dans `%LOCALAPPDATA%\VencordLauncher\preferences.txt`. Les plugins s'installent dans `<Vencord>/src/userplugins/<Plugin>/index.ts(x)`.

## Plugins utilisateurs (vencord-userplugins)

| Dossier | Nom Vencord | Rôle |
| --- | --- | --- |
| AutoWatch | AutoWatch | Ouvre les streams des personnes choisies dans le salon vocal |
| FollowUser | FollowUser | Suit une personne de salon vocal en salon vocal |
| InRole | InRole | Liste les membres d'un rôle (attribution d'origine à nin0dev à conserver) |
| JoinSound | JoinSound | Son Voicemeeter à l'arrivée en vocal (fichier `native.ts`, Windows uniquement) |
| LastOnline | LastOnline | Dernière présence observée (historique local) |
| Lookup | UserLookup | Fiche d'activité via BrixHub (`native.ts`). `KLIPY_APP_KEY` est optionnelle : ne jamais la committer |
| NotifyUserChanges | NotifyUserChanges | Notifications de changements (présence, profil, vocal…), composants animés |
| StreamPopout | StreamPopout | Stream dans une fenêtre séparée |
| StreamZoom | StreamZoom | Zoom étendu sur le lecteur de stream |

Le README du dépôt parle encore de « Neuf plugins » mais le premier commit en mentionnait sept. Il faut tenir le tableau à jour à chaque ajout de plugin.

## Plugin edoStereo (portage BetterDiscord → Vencord)

**Introuvable dans `vc/` au 29/11/2026.** Il est peut-être dans le checkout Vencord (`Documents\Vencord\src\userplugins`), ou il reste à écrire. Vérifier avant de le recréer.

Spécification :
- Stéréo dans les salons vocaux, nombre de canaux audio, bitrate, Spotify Pause Blocker, réglages dans Vencord.
- TS/TSX, `definePlugin` + `definePluginSettings`, `start()`/`stop()`.
- Trouver dynamiquement le module vocal (méthode `updateVideoQuality`), patcher ses méthodes, et garder chaque restauration dans un tableau `unpatchers` vidé dans `stop()`.
- Points fragiles : modules internes de Discord, détection du module vocal, restauration complète à la désactivation.
- De préférence, utiliser les `patches` Vencord (find/replace) quand c'est faisable. Sinon, garder le monkey-patch à l'exécution, mais avec une garde si le module est introuvable (log + toast, pas de crash).

## Conventions des plugins

- En-tête de licence Vencord GPL-3.0-or-later en haut de chaque fichier.
- Imports via les alias `@api/*`, `@utils/*`, `@webpack`, `@webpack/common`, `@components/*`, `@vencord/discord-types`.
- Les finders webpack sont lazy (`findComponentByCodeLazy`, `findByPropsLazy`…). Les libellés des réglages sont en français.
- Le code natif (Node/Electron) va dans `native.ts`. Il ne fonctionne qu'avec Discord Desktop.
- `stop()` doit tout défaire : listeners, intervalles, patches, éléments DOM.
- Tester : copier dans `src/userplugins`, puis `pnpm build`, redémarrer Discord, activer dans Paramètres → Vencord → Plugins.

## Fonctionnement interne de Vencord Manager

Une seule classe `Launcher`, **partielle**, répartie sur les fichiers `.cs` de `launcher/`. Un fichier correspond à un domaine. L'interface vient de `Launcher.xaml`, chargé par `XamlReader` depuis les ressources. Le code accède aux contrôles avec `View<T>("Nom")`. **Tout `x:Name` utilisé dans le code doit exister dans le XAML**, sinon l'application plante au démarrage.

- **Démarrage** (`Launcher.cs`) : chargement des préférences, du XAML, puis des `Initialize*()` de chaque fichier, puis `Translate()`, `RefreshWorkspace()` et `Navigate("Home")`. Au premier rendu, si `firstSetupCompleted` vaut faux, `FirstSetup` lance `PrepareWorkspace` en 4 étapes : outils (winget installe Git.Git, OpenJS.NodeJS.LTS, puis `npm i -g pnpm@<version épinglée>`), clone de Vencord officiel ou mise à jour, `pnpm install`, puis `pnpm build`.
- **Workflows** : toute action passe par `InWorkflow(run, requiresRepo)`. Il prend un verrou exclusif sur `%LOCALAPPDATA%\VencordLauncher\operation.lock` (plusieurs fenêtres possibles), gère `busy`, l'état, l'annulation (`operation` CancellationToken) et les erreurs (`ReportNotice` + console). `InApplyWorkflow` (`ActionIcons.cs`) ajoute l'animation du bouton Appliquer.
- **Exécution des commandes** (`Operations.cs` + `CommandProcess.cs`) : `Tool(name,args)` cherche l'exe ou le `.cmd` dans un PATH reconstruit, en **excluant le dossier du dépôt** (anti-détournement). Les `.cmd` passent par `cmd /c chcp 65001`. Sortie en UTF-8 avec repli sur l'encodage 1252 ou 850 (option « accents »). Les séquences ANSI deviennent des couleurs (`TerminalText`). Les processus sont rattachés à un Job Object, ce qui tue toute l'arborescence à l'annulation. La console accepte une saisie interactive (stdin). `pnpm inject` et `uninject` tapés à la main sont interceptés et redirigés vers le flux interne.
- **Éditions Discord** (`Workspace.cs`) : Stable, PTB, Canary et Dev dans `%LOCALAPPDATA%\Discord*\app-*\resources`. L'édition est « patchée » si `_app.asar` existe. Le chemin du `patcher.js` utilisé est lu dans le `require("…")` du shim `app.asar`. Une édition est « Installée » si ce chemin correspond à `<repo>\dist\patcher.js`.
- **Appliquer** (`DiscordOperations.cs`) : build (sauf avec « Appliquer le build existant »), puis téléchargement de `VencordInstallerCli.exe`, mis en cache 7 jours dans `%LOCALAPPDATA%\VencordLauncher\installer`. Discord est fermé (CloseMainWindow, puis Kill après 1,5 s, abandon à 5 s). Ensuite `--install --location <dossier>` est lancé avec `VENCORD_USER_DATA_DIR=<repo>` et `VENCORD_DEV_INSTALL=1`. Le résultat est vérifié en relisant le shim, puis Discord est relancé via `Update.exe --processStart`. Cette étape n'est pas annulable (`installerWriting`).
- **Git** (`GitOperations.cs`) : avant la mise à jour, un `git stash push --include-untracked` est créé avec le libellé « Vencord Manager backup <guid> » (option `autoStash`). Viennent ensuite `fetch` + `merge --ff-only`, puis `stash apply --index`. Les stashes déjà restaurés sont listés dans `restored-git.txt`. « Tout mettre à jour » enchaîne pull, install, build et apply.
- **Plugins** (`Workspace.cs`, `PluginImport.cs`, `UiverseControls.cs`) : scan de `src/userplugins` (dossier avec `index.ts(x)/js(x)` ou fichier unique) et lecture du `name:` dans `definePlugin({`. L'import se fait par glisser-déposer (dossier, fichier, `.zip`, `.rar`, `.7z`) ou avec un sélecteur de dossier. La copie passe par un dossier temporaire `.vcm-import-*`, refuse les écrasements et ignore `.git` et `node_modules`. Le préfixe `.vencord-disabled-` marque un plugin mis de côté : un bouton permet de le réactiver, mais **rien ne permet de désactiver un plugin à la demande**.
- **Auto-mise à jour** (`AppUpdates.cs`) : au chargement, l'API GitHub `releases/latest` de `smehk/vencord-manager-downloads` est interrogée. L'asset doit venir de github.com et avoir un digest sha256. Le téléchargement est vérifié (taille, hash, ProductName, version). Le programme se copie ensuite en `vcm-update.exe` dans `%TEMP%\vcm-up-*` et se relance avec `--apply-release <pid> <cible> <version> <digest>`. L'exe est remplacé par `File.Replace` avec retour en arrière en cas d'échec.
- **Apparence** : `Appearance.cs` (palettes sombre/claire, animations via `motion`), `AccentPicker.cs` (accent personnalisé ou argent), `ActionIcons.cs` (icônes vectorielles animées), `UiverseControls.cs` (switch jour/nuit, champ de commande).
- **Effets** : `ConsoleBackdrop` est une grille qui héberge un `WebView2CompositionControl` chargé avec `scene.html` (React). Les échanges passent par `PostWebMessageAsJson` : `{effect,preset,color,dark}`, `{brightness}` et des événements pointeur. Effets 1 à 4 : fonds de console (NeonGlyphs, HoloMosaic, CrystalizedBall, MicroSlats). Effet 6 : titre animé (Particle Text, ASCII Text, Magnet Letters, Glitch Text, Liquid Ripple, Elastic Mesh). L'id 5 n'est plus utilisé. `EffectFiles` extrait les DLL WebView2 embarquées dans `%LOCALAPPDATA%\VencordLauncher\effects-sdk\<sha256>`.
- **Traductions** (`Words.cs`) : chaque clé a 4 entrées dans l'ordre **fr, en, tr, ar** (ar = darija, interface de droite à gauche). Une clé absente renvoie la clé elle-même. Certaines clés sont construites dynamiquement : `SettingsCategory1..3`, `ConsoleBackgroundPresets0..4`.
- **Préférences** : `preferences.txt` est **positionnel, une valeur par ligne**. 0 thème, 1 langue, 2 dossier Vencord, 3 autoStash, 4 clearBefore, 5 accent, 6 page de code, 7 premier lancement terminé, 8 avertissement avant fermeture de Discord, 9 fond de console (`choix|couleur|preset×4|luminosité×4`), 10 couleur du titre, 11 titre personnalisé, 12 texte, 13 style, 14 taille. **Toute nouvelle préférence s'ajoute à la fin**, sans jamais décaler les lignes existantes. Écriture atomique avec `WriteAtomic`.

### Correctifs v1.0.1 (29/11/2026)
- Import de plugins : il prend désormais le verrou `operation.lock` via `AcquireOperationLock()`, partagé avec `InWorkflow`.
- `RemoveStaleUpdateFolders()` (`AppUpdates.cs`) supprime au démarrage les dossiers `%TEMP%\vcm-up-<guid>` de plus de 10 minutes.
- `tests/Run.ps1` lance `EffectsTest.cs` (fonds, puis `--titles`). WebView2 est requis. L'option `-SkipEffects` permet de l'ignorer.
- Version passée à 1.0.1.0.

### Ajouts du 29/11/2026 (React Bits, révision 8252a56)
- **Elastic Slider** (`ElasticSlider.cs`) : portage WPF natif du composant React Bits, dont les ressorts, l'étirement `rubber()` et les règles de dessin sont repris du `.jsx`. Il habille un `Slider` WPF existant, donc `Value`, `ValueChanged`, le clavier et l'accessibilité restent standard. Utilisé par `TitleSize` (remplissage `Text`) et `SceneBrightness` (remplissage = couleur du motif via `Background`). C'est un choix délibéré : une WebView2 de plus coûterait un processus et environ 100 Mo par slider.
- **Fonds** : Shape Waves (id 7, WebGPU via `vgpu`), CRT Warp (8), Plasma Wave (9). La position dans le menu ne correspond pas à l'id : `SceneEffects = {0,1,2,3,4,7,8,9}` dans `ConsoleBackground.cs`, car l'id 5 est abandonné et l'id 6 est le titre. Les préférences de la ligne 9 reçoivent les fonds 5 à 7 **en fin de ligne**, ce qui garde la compatibilité avec les anciens fichiers.
- **Titre** : Elastic Mesh = style 5 (`titleStyle` 0–5).
- `scene.jsx` : `setPointerCapture`/`releasePointerCapture` ne lèvent plus d'erreur, car les événements de l'hôte sont synthétiques. Un `onError` envoie `effect-error`, et l'hôte affiche alors `EffectUnsupported`.
- **Performances** (`ConsoleBackdrop.cs`) :
  - `--renderer-process-limit=1 --disable-background-networking` : un seul processus de rendu pour toutes les vues d'effets, et aucun trafic réseau ;
  - `MemoryUsageTargetLevel.Low` après 9 s sans interaction, puis `Normal` dès le pointeur ou un changement d'effet ;
  - la vue se recrée seule (2 fois au plus) si son processus plante (`ProcessFailed`).
- Champ du titre : style `Field` dans `Launcher.xaml` (texte d'aide = `Tag` = `TitlePlaceholder`). Les fausses lignes de code de l'aperçu ont été retirées.

### Changements du 29/11/2026 (soir)
- **Mode clair supprimé** : l'application est uniquement sombre. La ligne Apparence (interrupteur jour/nuit) et le style `ThemeSwitch` sont retirés, ainsi que les branches `dark ? … : …`. La ligne 0 de `preferences.txt` vaut toujours `dark`, pour la compatibilité. `SetEffect`/`SetTitle` ne prennent plus de paramètre `dark`, et `scene.jsx` est fixé en sombre.
- **WebGPU** : la scène est servie à `https://vcm.effects/scene.html` (requête interceptée en mémoire par `WebResourceRequested`, jamais envoyée sur le réseau). Avec `NavigateToString`, la page `data:` n'est pas un contexte sécurisé, donc `navigator.gpu` n'existe pas et Shape Waves échouait sur toutes les machines.
- Le slider de taille du titre est rempli avec `Accent`. L'icône du champ de commande utilise `Text` (blanc).

### Changements du 01/12/2026
- **Fenêtres de question** (`Dialogs.cs`) : `Confirm`/`Ask` passent par `ShowDialogCard`, une fenêtre sans bordure. Le voile `Scrim` assombrit l'application. Le bouton principal a `Uid="Primary"`. L'import a sa propre carte (`ConfirmImport`).
- **Glisser-déposer** (`PluginImport.cs`) : il fonctionne sur toute la fenêtre. **Ne jamais ouvrir de fenêtre modale dans `Drop`** : l'Explorateur garde son curseur tant que le gestionnaire n'a pas rendu la main. `ReceiveDrop` est donc lancé par `BeginInvoke`. `DragLeave` arrive aussi entre deux contrôles, d'où le délai `dropLeave` de 120 ms.
- **Dossier animé** (`FolderArt.cs`) : portage WPF de uiverse.io/Cobp/mighty-pig-13 (MIT), avec la perspective calculée à la main.
- **Page de mise à jour** (`UpdatePage.cs`) : elle s'ouvre seule quand une version est trouvée. Si une tâche ou une question est en cours, elle attend (`updatePagePending`). « Plus tard » la ferme jusqu'au prochain démarrage ou à la prochaine vérification, et le bouton de la barre de titre la rouvre. Elle affiche le texte de la release GitHub sans liens ni images. Ce texte vient de `installer/NOUVEAUTES.md` : **à réécrire avant chaque publication**. Sa première ligne doit contenir le numéro de version, sinon `publish.yml` refuse de publier.
- **Elastic Mesh** : un maillage par lettre (`aPart`/`vPart`, 64 lettres au plus). Les écritures liées, comme l'arabe, sont découpées par forme séparée. `pad`/`inset` (20 px) laisse de la place pour tirer une lettre. La sortie de la souris arrive par l'événement `blur`. `EffectsTest --titles` vérifie qu'une seule lettre bouge, puis revient.
- **Analyse avant l'import** (`PluginInspection.cs`) : rien n'est copié avant `InspectPlugins`, puis la confirmation.
  - Elle cherche les plugins jusqu'à 3 niveaux de dossiers. Un ZIP dont les fichiers sont à la racine devient **un dossier au nom du ZIP**, nettoyé par `CleanPluginName` (`(1)`, `-main`…). Un `index.*` n'est donc jamais copié à la racine de `userplugins`.
  - `MissingImport` suit les imports relatifs depuis l'index et `native`. Un fichier manquant bloque l'ajout, car il casserait la compilation de Vencord. Vérifié sur 188 vrais plugins, sans refus par erreur.
  - Les `.zip` sont ouverts en .NET. Les `.rar` et `.7z` passent par `System32\tar.exe` (les vieux Windows 10 peuvent ne pas lire certains formats : l'utilisateur voit alors un message). Tout est extrait dans `%TEMP%\vcm-import-<guid>`, avec un maximum de 200 Mo et 5 000 éléments, et sans écriture hors du dossier.
  - Les raisons de refus sont les clés `PluginIssue*` de `Words.cs`.
- **Filets de sécurité** (`PluginRecovery.cs`) : si `pnpm build` échoue, `BrokenPlugins` lit les blocs `[ERROR]` d'esbuild, nomme le plugin et propose de le mettre de côté (préfixe `.vencord-disabled-`), puis relance la compilation. Le bouton **Réactiver** de la page Plugins le remet en place. `FindVencordFolder` retrouve Vencord depuis son dossier parent ou un sous-dossier. Un dossier non vide sans `.git` ni `package.json` valide est refusé. Si `node_modules` manque, les dépendances sont installées avant la compilation.
- **Fichiers mal placés** (`MisplacedItems`, `PluginRecovery.cs`) : avant chaque compilation, l'app cherche dans `userplugins` ce qui casse vraiment Vencord (vérifié par de vraies compilations) : `index.tsx` seul (**même complet**), code sans plugin, `.md`, `.zip`, dossier sans index. Elle propose de les déplacer dans `userplugins/.fichiers-retires/<date>`, ignoré par Git et Vencord. `index.ts` et `.css` seuls sont sans danger.
- **Aide sur les erreurs** (`ErrorHelp.cs`) : `ExplainError` lit le message, le code de sortie et la sortie (`CommandException`). **La première règle qui correspond gagne** : causes précises d'abord, règles `-00` de chaque outil à la fin. Chaque texte `Help*` de `Words.cs` contient l'explication, `\n`, puis la solution. Pour ajouter une erreur : une règle, un texte en 4 langues et un cas dans `TestErrorHelp`. Les codes `VCM-…` ne doivent pas changer. Le rapport est affiché en entier, masqué par `Redact`, limité à 1 900 caractères et jamais envoyé automatiquement.
- **Sélecteur de dossier** (`FolderPicker.cs`) : fenêtre Windows moderne, par COM.
- **Couleur du titre** (`ColorPicker.cs`) : sélecteur maison (carré saturation/luminosité, teinte, code hexadécimal) dans un `Popup`. Il remplace `ColorDialog` et sert aussi au fond de console. La couleur change en direct et n'est enregistrée qu'à la fermeture. **WPF verrouille les pinceaux placés dans `Resources`** : il faut en créer un nouveau, jamais modifier l'ancien.
- **Tous les titres** : environ 60 images/s (mesuré par `EffectsTest --titles`) et 20 px de marge. Ils bougent à l'apparition et sous la souris, puis reviennent à un état net et immobile. `restful` ajoute ce comportement à Particle, ASCII et Glitch Text. Réglages ajoutés : `spacing`, `maxCount`, `heatRange` et `heatStart` (Particle), `textSize` (ASCII : contours nets remplis de caractères). `useFittedSize` réduit les textes trop longs. Les fonds de console restent à 24 images/s.
- **Titres maison** (`launcher/Effects/Titles/`) : `magnetLetters.js` (style 2) remplace Shuffle et `liquidRipple.js` (style 4) remplace Tech Text, aux mêmes positions pour garder les préférences. `TitleCanvas.jsx` gère le canevas et la souris. Pour tous les titres, la scène n'a pas de limite de durée : **ils doivent donc cesser eux-mêmes de demander des images au repos** (vérifié par le test). GSAP n'est plus une dépendance. `EffectsTest --titles` vérifie le survol, le clic maintenu, le relâchement et le retour au repos (`VCM_TITLE_SHOTS` enregistre les images).
- `ObserveControl` applique le modèle des contrôles, même dans un bloc caché. Un bouton posé sur une carte reçoit seul un fond visible (`IsOnCard`), et `Uid="Quiet"` le rend transparent.
- **Taille fixe** : `ResizeMode="CanMinimize"` et `ResizeBorderThickness="0"`. `FitWindow` réduit seulement une fenêtre trop grande pour l'écran. `DpiChanged` remonte aussi depuis les effets : ne réagir qu'à celui de la fenêtre.
- **Textes** : ils passent à la ligne par défaut, aussi dans les boutons et les listes (`ContentPresenter.Resources`). `tests/TextFit.cs` cherche les textes coupés sur les pages (4 langues, 3 tailles) et dans les fenêtres de question, d'erreur et d'import.
- **Échelle visuelle** (`Launcher.xaml`) : rayons `RadiusSmall/Medium/Large` et textes `TextCaption` à `TextDisplay`. Contours clavier : `KeyboardCue`, `PillCue` et `CompactCue` (leur rayon ne dépasse pas la moitié de la hauteur).
- **Protection des dossiers de Windows** (`ErrorHelp.cs`) : l'accès contrôlé aux dossiers peut empêcher l'app d'écrire dans `Documents\Vencord`. `FolderIsProtected` lit le registre et fait un petit essai d'écriture, puis affiche `VCM-WIN-10`. **Ne jamais contourner cette protection** (pas de copie par un autre programme). Une app autorisée doit être redémarrée.
- **Elastic Mesh** : `pushLetters` mesure les bords des lettres bande par bande et pousse les voisines sans changer leur ordre. Les écritures liées ne sont pas concernées (`state.solid`).
- **Éditions de Discord** : l'état est sous le nom, et chaque édition présente a un bouton Ouvrir (`RunDiscordStep(true, edition)`). Il ne change pas l'édition choisie.
- **Messages** : les clés de `GoodNotices` (`Operations.cs`) s'affichent en vert, les autres en orange.

### Installateur et publication (29/11/2026)
- `installer/VencordManager.iss` (Inno Setup 6.1+, UTF-8 avec BOM) : installation **par utilisateur** dans `%LOCALAPPDATA%\Programs\Vencord Manager` (`PrivilegesRequired=lowest`), pour que la mise à jour automatique puisse remplacer l'exe sans droits administrateur. Il crée les raccourcis et le désinstalleur, et installe WebView2 (bootstrapper Microsoft) seulement s'il manque. **Ne jamais changer `AppId`.**
- `Préparer une mise à jour.cmd` compile l'exe dans `work/vencord-manager-downloads/`, puis y copie `installer/VencordManager.iss` et `launcher/Launcher.ico` (sous le nom `installer/VencordManager.ico`) via node.
- Le workflow `publish.yml` (dépôt de téléchargement) compile l'installateur avec ISCC (via choco s'il est absent), puis publie `VencordManager.exe` **et** `VencordManagerSetup.exe`. Le fichier `VencordManager.exe` doit rester dans chaque release, avec ce nom exact : les versions installées (dès la 1.0.0) le cherchent pour se mettre à jour.
- PowerShell (5 et 7) : pas d'apostrophe typographique (’) dans une chaîne entre apostrophes droites, ni dans les `.ps1` ni dans le workflow.

### Compiler et piéger les erreurs
- `Compiler Vencord Manager.cmd` (à la racine) lance les tests puis recompile `VencordManager.exe` à la racine, puis l'ouvre. Le Manager doit être fermé. `work\outils\build-only.cmd` compile sans tester.
- **PowerShell 5 : jamais d'apostrophe typographique (’) dans une chaîne entre apostrophes droites** dans les `.ps1`. Il la prend pour la fin de la chaîne et tout le script devient illisible.
- Résolu (29/11/2026) : l'`ObjectDisposedException` de `EffectsTest --titles` sur ASCII Text venait du test. Après un plantage du processus de rendu, `ConsoleBackdrop` jette la vue et en recrée une, mais le test scriptait encore l'ancienne. Le test reprend maintenant la nouvelle vue et affiche la cause (« vue WebView2 recréée »). L'app n'avait pas de bug.

### Vérifier les effets sans Windows
`scene.html` se régénère à l'identique sous Linux (`npm ci && node build.cjs`, vérifié bit à bit). On peut tester le rendu avec Chrome headless + Playwright : injecter un faux `window.chrome.webview` (addEventListener/postMessage) avant `<div id="root">`, puis envoyer `{effect,preset,text,size,color,dark}`.

## Vencord Manager : build, tests, publication

- Build : `launcher/Build.ps1 [-OutputPath …]`. Il utilise `csc.exe` de `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`. **Tout nouveau fichier `.cs` de `launcher/` est compilé automatiquement.** Les ressources (XAML, PNG, scene.html, DLL WebView2) sont embarquées.
- Effets : `cd launcher/Effects && npm install && npm run build` régénère `scene.html`. Ne pas modifier `scene.html` à la main.
- Tests : `Tester Vencord Manager.cmd`. Les 4 scénarios doivent passer avant toute publication.
- Publication : incrémenter les deux versions de `AssemblyInfo.cs`, lancer les tests, puis `Préparer une mise à jour.cmd`, puis pousser `work/vencord-manager-downloads`. Le workflow GitHub crée la release `vX.Y.Z` et refuse les versions déjà publiées ou inférieures.
- Le Manager respecte la version de pnpm épinglée dans le `packageManager` du checkout. Il fait un stash Git (« Vencord Manager backup ») avant les opérations risquées.

## Historique Git

- `vc/` : **public** depuis le 29/11/2026 sur https://github.com/smehk/vencord-manager (remote `origin`, branche `main`, licence détectée GPL-3.0, topics vencord/discord/windows/wpf/webview2). Avant le premier push, tout l'historique a été réécrit : auteur et committer = `smehk <smehk@users.noreply.github.com>`, dates d'origine conservées. Le `user.email` local du dépôt est cette adresse noreply ; l'e-mail global de la machine est personnel, donc **toujours vérifier `git config user.email` avant de commiter dans un autre dépôt** (`work/vencord-manager-downloads` est aussi réglé en noreply). Plus jamais de réécriture d'historique maintenant que c'est publié. Audit : aucun secret, jamais de `work/` ni de `vencord-userplugins/` commité.
- `.gitattributes` : `*.cmd` en CRLF (sinon `goto` casse dans cmd.exe) et `scene.html` en `-text` (gardé tel que produit par esbuild, sinon `autocrlf` le convertit en CRLF et l'exe embarque une copie différente).
- Release **v1.0.1** publiée le 29/11/2026 sur `smehk/vencord-manager-downloads` (commit b4d41e9) : `VencordManager.exe` (sha256 85bcc8cc…) et `VencordManagerSetup.exe`. L'installateur a été testé : installation silencieuse OK, l'app installée affiche « Version du Manager 1.0.1 ». La 1.0.0 choisit l'asset par son nom exact `VencordManager.exe` et ignore les autres.
- Open source : le code du Manager est en GPL-3.0. Les composants React Bits de `launcher/Effects/` restent sous MIT + Commons Clause (on ne les vend pas et on ne les redistribue pas seuls), les DLL WebView2 sous la licence Microsoft de `sdk/LICENSE.txt`. Tout nouvel effet ou nouvelle dépendance doit être ajouté à `THIRD_PARTY_NOTICES.md`.
- `vencord-userplugins` : « Publier les sept plugins Vencord », puis « Ajouter StreamPopout et StreamZoom et harmoniser les noms ».

## Règles de travail

1. Ne pas réécrire le code existant sans nécessité. Faire des changements ciblés et minimaux.
2. Ne supprimer aucune fonctionnalité sans justification explicite.
3. Avant chaque modification, vérifier la compatibilité avec la version actuelle de Vencord et de Discord, et les effets sur les autres plugins et le Manager.
4. Garder le français partout (UI, commits, README). Pour le Manager, ajouter les nouvelles chaînes dans `Words.cs` pour toutes les langues.
5. Ne jamais committer de secrets (`KLIPY_APP_KEY`, tokens) ni d'exe dans `vc/`.
6. Ne pas nettoyer `work/` sans demander : il contient des originaux de référence et un dépôt de publication.

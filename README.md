# Vencord Manager

Application Windows (C# / WPF) qui prépare, compile et applique Vencord et des plugins personnels à Discord.

- **Utilisateurs** : tout est expliqué sur la page de téléchargement, [smehk/vencord-manager-downloads](https://github.com/smehk/vencord-manager-downloads).
- **Développement** : l'architecture, les conventions et les pièges connus sont décrits dans [`CLAUDE.md`](CLAUDE.md).

## Compiler et tester

- `Compiler Vencord Manager.cmd` lance les tests (`tests/Run.ps1`), recompile `VencordManager.exe` à la racine, puis l'ouvre. Ferme le Manager avant.
- `Tester Vencord Manager.cmd` lance seulement les tests.
- Les effets animés se trouvent dans `launcher/Effects` : `npm ci && node build.cjs` régénère `scene.html`.

## Publier une version

1. Augmente les deux numéros de version dans `launcher/AssemblyInfo.cs` (par exemple `1.0.2.0`). Sans ça, GitHub refuse la publication et les applications installées ne voient rien de nouveau.
2. Lance `Tester Vencord Manager.cmd`, puis `Préparer une mise à jour.cmd`. Ce script copie `VencordManager.exe`, l'installateur (`installer/VencordManager.iss`) et l'icône dans `work/vencord-manager-downloads`.
3. Dans GitHub Desktop, sélectionne `vencord-manager-downloads`, valide les changements et clique sur **Push origin**.
4. GitHub Actions compile `VencordManagerSetup.exe` (Inno Setup) et crée la release `vX.Y.Z` avec les deux fichiers.

> Chaque release doit contenir un fichier nommé exactement `VencordManager.exe` : c'est lui que les versions déjà installées téléchargent pour se mettre à jour.

## Contribuer

Les issues et les pull requests sont les bienvenues. Garde les changements ciblés, lance `Tester Vencord Manager.cmd` avant de proposer une modification, et ajoute toute nouvelle phrase de l'interface dans `launcher/Words.cs` pour toutes les langues.

Vencord Manager n'est pas affilié à Discord ni à Vencord. Modifier le client Discord va contre ses conditions d'utilisation : à utiliser à tes risques.

## Licence

Le code de Vencord Manager est publié sous licence **GNU GPL v3** (voir [`LICENSE`](LICENSE)), comme Vencord.

Certains fichiers gardent la licence de leur auteur : les effets animés de `launcher/Effects/` viennent de [React Bits](https://reactbits.dev) (MIT + Commons Clause), et les DLL de `launcher/Effects/sdk/` sont celles du SDK WebView2 de Microsoft. Le détail est dans [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).

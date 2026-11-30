<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/banner-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="docs/assets/banner-light.svg">
    <img src="docs/assets/banner-light.svg" width="100%" alt="Vencord Manager : installe Vencord et tes plugins dans Discord, sans terminal ni commande à taper">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/smehk/vencord-manager-downloads/releases/latest"><img src="https://img.shields.io/github/v/release/smehk/vencord-manager-downloads?style=flat-square&label=version&color=101013" alt="Dernière version"></a>
  <a href="#installation"><img src="https://img.shields.io/badge/Windows-10%20%7C%2011-101013?style=flat-square" alt="Windows 10 et 11"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-GPL--3.0-101013?style=flat-square" alt="Licence GPL-3.0"></a>
</p>

<p align="center"><b>Français</b> · <a href="README.en.md">English</a></p>

Vencord Manager est une application Windows qui installe [Vencord](https://vencord.dev) sur Discord et le garde à jour. Elle prépare tout ce qu'il faut, compile Vencord avec tes plugins et l'applique à Discord en un clic. Tu n'as besoin ni de terminal, ni de connaissances en programmation.

<p align="center">
  <a href="https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe"><b>Télécharger pour Windows</b></a>
  ·
  <a href="https://github.com/smehk/vencord-manager-downloads/releases">Toutes les versions</a>
</p>

## Aperçu

Choisis ton édition de Discord à gauche, puis applique Vencord. La console, à droite, affiche chaque étape.

<p align="center">
  <img src="docs/assets/apercu.png" width="100%" alt="Écran principal de Vencord Manager : à gauche les éditions de Discord détectées (Stable, PTB, Canary, Dev) marquées Installé et le bouton Appliquer à Stable, à droite la console">
</p>

## Fonctionnalités

<table>
<tr>
<td width="30%"><a href="#installation"><img src="docs/assets/fonctions/installation.svg" width="100%" alt="Git, Node.js et pnpm cochés, puis Vencord. Voir l'installation"></a></td>
<td>

### Installation guidée

Au premier lancement, l'application installe Git, Node.js et pnpm s'ils manquent, télécharge Vencord et le compile.

</td>
</tr>
<tr>
<td width="30%"><a href="#mettre-vencord-sur-discord"><img src="docs/assets/fonctions/appliquer.svg" width="100%" alt="Le bouton Appliquer à Stable. Voir les étapes"></a></td>
<td>

### Un bouton pour appliquer

Vencord est compilé puis branché sur Discord avec l'installateur officiel de Vencord. Discord redémarre tout seul.

</td>
</tr>
<tr>
<td width="30%"><a href="#ajouter-un-plugin"><img src="docs/assets/fonctions/plugins.svg" width="100%" alt="Un dossier glissé dans la fenêtre. Voir les étapes"></a></td>
<td>

### Tes propres plugins

Glisse un fichier ou un dossier de plugin dans la fenêtre, il est copié au bon endroit.

</td>
</tr>
<tr>
<td width="30%"><a href="#garder-tout-à-jour"><img src="docs/assets/fonctions/sauvegarde.svg" width="100%" alt="Des modifications mises de côté, puis remises en place. Voir les étapes"></a></td>
<td>

### Sauvegarde avant mise à jour

Avant chaque mise à jour de Vencord, tes modifications sont mises de côté puis remises en place.

</td>
</tr>
<tr>
<td width="30%"><a href="#en-cas-de-problème"><img src="docs/assets/fonctions/retour.svg" width="100%" alt="Une prise débranchée. Voir l'aide"></a></td>
<td>

### Retour en arrière

Un bouton retire Vencord et rend à Discord son état d'origine.

</td>
</tr>
<tr>
<td width="30%"><a href="#mettre-vencord-sur-discord"><img src="docs/assets/fonctions/editions.svg" width="100%" alt="Les éditions Stable, PTB, Canary et Dev. Voir les étapes"></a></td>
<td>

### Toutes les éditions

L'application prend en charge Discord Stable, PTB, Canary et Dev.

</td>
</tr>
<tr>
<td width="30%"><a href="#garder-tout-à-jour"><img src="docs/assets/fonctions/mise-a-jour.svg" width="100%" alt="Un fichier téléchargé et vérifié. Voir les étapes"></a></td>
<td>

### Mise à jour automatique

L'application cherche les nouvelles versions à chaque ouverture et te propose de les installer. Le fichier téléchargé est vérifié avant l'installation.

</td>
</tr>
<tr>
<td width="30%"><img src="docs/assets/fonctions/langues.svg" width="100%" alt="La liste des langues, avec le français sélectionné"></td>
<td>

### Quatre langues

L'interface est disponible en français, anglais, turc et darija marocaine.

</td>
</tr>
</table>

## Installation

Il te faut Windows 10 ou 11 et l'application Discord installée sur le PC (pas la version navigateur).

1. Télécharge [`VencordManagerSetup.exe`](https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe) et ouvre-le.
2. Si Windows affiche « Windows a protégé votre ordinateur », clique sur **Informations complémentaires**, puis sur **Exécuter quand même**. Ce message apparaît pour les applications sans certificat payant.
3. Clique sur **Suivant**, puis sur **Installer**. Les droits administrateur ne sont pas nécessaires.
4. Laisse **Lancer Vencord Manager** coché et clique sur **Terminer**.

Au premier lancement, l'application se prépare en quatre étapes, affichées dans la console :

1. Vérification des outils
2. Préparation du dossier Vencord
3. Installation des dépendances
4. Compilation de Vencord

Cela prend quelques minutes. Si Windows demande d'autoriser une installation pendant ce temps, accepte-la. La console affiche ensuite « Vencord est prêt ».

## Utilisation

### Mettre Vencord sur Discord

1. Sous **Édition de Discord**, sélectionne ton édition (en général **Stable**).
2. Clique sur **Appliquer à Stable**.
3. Si Discord est ouvert, l'application te demande l'autorisation de le fermer. Il redémarre ensuite avec Vencord.
4. Dans Discord, active tes plugins dans **Paramètres utilisateur → Vencord → Plugins**.

### Ajouter un plugin

1. Ouvre l'onglet **Plugins**.
2. Glisse le fichier ou le dossier du plugin dans la fenêtre, ou clique sur **Ajouter**, puis confirme la copie.
3. Reviens à la console et clique sur **Appliquer à Stable**.

N'ajoute que des plugins qui viennent de sources de confiance : un plugin a accès à tout ton Discord.

### Garder tout à jour

- **Vencord et tes plugins** : clique sur **Tout mettre à jour et appliquer**.
- **L'application** : elle vérifie à chaque ouverture si une nouvelle version existe et te propose de l'installer. Tu peux aussi vérifier dans **Paramètres → Vérifier les mises à jour du Manager**.

### En cas de problème

<details>
<summary>Discord ne s'ouvre plus correctement</summary>

Dans la section **Maintenance**, ouvre **Actions avancées** et clique sur **Retirer Vencord de cette édition**. Discord revient à son état d'origine. Tu pourras appliquer Vencord à nouveau plus tard.
</details>

<details>
<summary>La préparation s'est arrêtée</summary>

Lis le message en rouge dans la console, puis clique sur **Réessayer la configuration**. Si une installation d'outil a été refusée, relance-la et accepte la demande de Windows.
</details>

<details>
<summary>Mon édition de Discord n'apparaît pas</summary>

L'application cherche Discord dans le dossier habituel de chaque édition. Vérifie que l'application Discord est installée et que tu l'as ouverte au moins une fois, puis clique sur le bouton d'actualisation à côté du titre.
</details>

<details>
<summary>Désinstaller</summary>

Retire d'abord Vencord de Discord (voir plus haut), puis désinstalle l'application dans **Paramètres Windows → Applications → Applications installées**. Tes réglages et ton dossier Vencord sont conservés.
</details>

<details>
<summary>Installation silencieuse et version portable</summary>

- Installation sans fenêtre : `VencordManagerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`
- Chaque [version](https://github.com/smehk/vencord-manager-downloads/releases) propose aussi `VencordManager.exe`, un seul fichier sans installation.
</details>

## Personnalisation

L'interface est sombre, et tu peux l'adapter à ton goût dans **Paramètres → Apparence & Console** :

- la couleur d'accent de toute l'application ;
- le titre du panneau : ton propre texte, un style animé, sa taille et sa couleur ;
- un fond animé pour la console, parmi sept motifs, avec sa couleur, sa luminosité et un aperçu en direct.

<p align="center">
  <img src="docs/assets/personnalisation.png" width="100%" alt="Paramètres, catégorie Apparence et Console : couleur d'accent ambre, titre Vencord Manager en style Elastic Mesh, fond de console Crystalized Ball avec son aperçu en direct">
</p>

## Architecture

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture-dark.svg">
    <source media="(prefers-color-scheme: light)" srcset="docs/assets/architecture-light.svg">
    <img src="docs/assets/architecture-light.svg" width="100%" alt="Schéma : Vencord Manager installe Git, Node.js et pnpm (1), clone Vencord depuis GitHub dans Documents\Vencord (2), le compile en dist\patcher.js (3), puis l'installateur officiel le branche sur Discord (4)">
  </picture>
</p>

### Comment ça marche

1. **Outils.** Au premier lancement, l'application vérifie Git, Node.js et pnpm, et installe ceux qui manquent.
2. **Sources.** Elle clone le dépôt officiel [Vendicated/Vencord](https://github.com/Vendicated/Vencord) dans `Documents\Vencord`. Le dossier se change dans **Paramètres**.
3. **Compilation.** `pnpm install` puis `pnpm build` produisent `dist\patcher.js`. Tes plugins sont compilés avec, depuis `src\userplugins`.
4. **Application.** L'installateur officiel `VencordInstallerCli.exe` branche Discord sur ce fichier, puis l'application vérifie le résultat et relance Discord.

Les étapes 1 et 2 n'ont lieu qu'au premier lancement. Les étapes 3 et 4 reviennent à chaque clic sur **Appliquer**.

Une seule opération peut modifier le dossier Vencord à la fois, même si plusieurs fenêtres sont ouvertes. Avant une mise à jour, tes modifications locales sont mises de côté avec `git stash`, puis réappliquées.

<details>
<summary>Emplacements des fichiers</summary>

| Quoi | Où |
| --- | --- |
| Application installée | `%LOCALAPPDATA%\Programs\Vencord Manager` |
| Réglages | `%LOCALAPPDATA%\VencordLauncher\preferences.txt` |
| Caches (effets, installateur Vencord) | `%LOCALAPPDATA%\VencordLauncher\` |
| Sources de Vencord | `Documents\Vencord` (par défaut) |
</details>

<details>
<summary>Configuration requise</summary>

- Windows 10 ou 11, avec .NET Framework 4 (inclus dans Windows).
- Microsoft Edge WebView2, pour les effets animés seulement. Il est préinstallé sur Windows 11, et l'installateur l'ajoute s'il manque. Sans lui, l'application fonctionne, simplement sans effets.
- Git, Node.js et la version de pnpm demandée par Vencord, installés au premier lancement s'ils manquent.
</details>

## Signaler un problème

Ouvre un [ticket](https://github.com/smehk/vencord-manager/issues) en décrivant ce que tu faisais, ce que tu attendais et ce qui s'est passé. Joins une capture de la console et indique ta version de Windows et l'édition de Discord concernée.

## Licence

Vencord Manager est publié sous licence [GPL-3.0](LICENSE). Certains composants gardent la licence de leur auteur, comme les effets animés issus de React Bits et les bibliothèques de Microsoft WebView2 : le détail est dans [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Vencord Manager n'est affilié ni à Discord ni à Vencord. Les clients modifiés ne sont pas autorisés par les conditions d'utilisation de Discord : tu l'utilises à tes propres risques.

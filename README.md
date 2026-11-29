<div align="center">

<img src="launcher/Launcher.png" width="120" alt="Icône de Vencord Manager">

# Vencord Manager

**Vencord sur Discord, en un clic.**

Installe, met à jour et applique [Vencord](https://vencord.dev) et tes plugins sur Discord pour Windows,<br>
sans ouvrir de terminal et sans taper une seule commande.

[![Version](https://img.shields.io/github/v/release/smehk/vencord-manager-downloads?style=flat-square&label=version&color=5865F2)](https://github.com/smehk/vencord-manager-downloads/releases/latest)
[![Téléchargements](https://img.shields.io/github/downloads/smehk/vencord-manager-downloads/total?style=flat-square&label=t%C3%A9l%C3%A9chargements&color=57F287)](https://github.com/smehk/vencord-manager-downloads/releases)
[![Windows 10 et 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?style=flat-square&logo=windows&logoColor=white)](#-ce-quil-te-faut)
[![Licence GPL-3.0](https://img.shields.io/badge/licence-GPL--3.0-lightgrey?style=flat-square)](LICENSE)

<br>

<a href="https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe">
  <img src="https://img.shields.io/badge/T%C3%A9l%C3%A9charger%20pour%20Windows-5865F2?style=for-the-badge&logo=windows&logoColor=white" alt="Télécharger pour Windows" height="44">
</a>

<sub>Gratuit · Sans droits administrateur · Mises à jour automatiques</sub>

</div>

---

## ✨ Ce que fait Vencord Manager

<table>
<tr>
<td width="50%" valign="top">

**🖱️ Tout en un clic**<br>
Un seul bouton installe Vencord sur ton Discord. Fini les commandes à recopier depuis un tutoriel.

</td>
<td width="50%" valign="top">

**🧩 Tes plugins, simplement**<br>
Glisse un plugin dans la fenêtre, clique sur Appliquer : il est dans Discord.

</td>
</tr>
<tr>
<td valign="top">

**🔄 Toujours à jour**<br>
Vencord se met à jour en un clic, et l'application se met à jour toute seule.

</td>
<td valign="top">

**🛟 Réversible à tout moment**<br>
Un bouton remet Discord comme avant. Tes modifications sont sauvegardées avant chaque mise à jour.

</td>
</tr>
<tr>
<td valign="top">

**🎨 Une interface soignée**<br>
Thème sombre, couleur d'accent, fonds animés et titre personnalisable.

</td>
<td valign="top">

**🌍 En plusieurs langues**<br>
Français, English, Türkçe et darija marocaine.

</td>
</tr>
</table>

---

## 🚀 Bien démarrer

### ✅ Ce qu'il te faut

- Un PC sous **Windows 10 ou Windows 11**.
- **Discord installé** sur ce PC : l'application, pas la version dans le navigateur.
- Une connexion Internet.

C'est tout. Les outils techniques dont l'application a besoin s'installent tout seuls.

### 1️⃣ Télécharger

Clique sur le bouton **[Télécharger pour Windows](https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe)** en haut de cette page. Le fichier `VencordManagerSetup.exe` arrive dans ton dossier **Téléchargements**.

### 2️⃣ Installer

1. Ouvre `VencordManagerSetup.exe`.
2. Si une fenêtre bleue **« Windows a protégé votre ordinateur »** apparaît, clique sur **Informations complémentaires**, puis sur **Exécuter quand même**.
   <details>
   <summary>Pourquoi ce message ?</summary>

   Windows l'affiche pour toutes les applications qui n'ont pas de certificat payant. Il ne veut pas dire que le fichier est dangereux.
   </details>
3. Clique sur **Suivant**, puis sur **Installer**. Pas besoin d'être administrateur.
4. Laisse la case **Lancer Vencord Manager** cochée et clique sur **Terminer**.

### 3️⃣ Laisser l'application se préparer

Au premier lancement, Vencord Manager prépare tout seul ce dont il a besoin. Tu vois sa progression en **4 étapes** dans la console :

1. vérification et installation des outils (Git, Node.js et pnpm) ;
2. téléchargement de Vencord ;
3. installation des dépendances ;
4. compilation de Vencord.

> [!NOTE]
> Ça peut prendre **quelques minutes**. Si Windows te demande d'autoriser une installation pendant ce temps, accepte-la.

Quand c'est fini, la console affiche : *« Vencord est prêt. »*

### 4️⃣ Mettre Vencord sur Discord

1. Dans **Édition de Discord**, choisis ta version. C'est presque toujours **Stable**.
2. Clique sur le grand bouton **Appliquer à Stable**.
3. Discord se ferme, puis se rouvre tout seul **avec Vencord**. 🎉

Pour activer des plugins, va dans Discord : **Paramètres utilisateur → Vencord → Plugins**.

---

## 🧩 Ajouter tes propres plugins

1. Dans Vencord Manager, ouvre l'onglet **Plugins**.
2. **Glisse** le fichier ou le dossier du plugin dans la fenêtre, ou clique sur **Ajouter** pour le choisir.
3. Retourne dans l'onglet **Console** et clique sur **Appliquer à Stable** (ou ton édition).
4. Dans Discord, active le plugin dans **Paramètres utilisateur → Vencord → Plugins**.

> [!WARNING]
> Un plugin peut tout faire dans ton Discord. N'ajoute que des plugins qui viennent de sources de confiance.

---

## 🔄 Les mises à jour

| Quoi | Comment |
| --- | --- |
| **Vencord Manager** | Rien à faire. À l'ouverture, l'application te propose la nouvelle version : clique sur **Oui**, elle se met à jour et redémarre. |
| **Vencord et tes plugins** | Clique sur **Tout mettre à jour et appliquer**. Tes modifications locales sont sauvegardées avant, puis remises en place. |

---

## 🛟 Un souci ?

<details>
<summary><b>Discord ne s'ouvre plus correctement</b></summary>

Dans Vencord Manager, section **Maintenance**, ouvre **Actions avancées** et clique sur **Retirer Vencord de cette édition**. Discord redevient normal. Tu pourras réappliquer Vencord plus tard.
</details>

<details>
<summary><b>Un message d'erreur s'affiche</b></summary>

Ferme Vencord Manager, rouvre-le et réessaie. Le message en rouge dans la console indique ce qui bloque. Si la préparation s'est arrêtée, clique sur **Réessayer la configuration**.
</details>

<details>
<summary><b>Il ne trouve pas mon Discord</b></summary>

Vérifie que Discord est bien installé (l'application, pas le site) et que tu l'as ouvert au moins une fois. Les versions Stable, PTB, Canary et Dev sont reconnues.
</details>

<details>
<summary><b>Je veux tout désinstaller</b></summary>

1. Dans Vencord Manager, retire d'abord Vencord de Discord (voir plus haut).
2. Ensuite : **Paramètres Windows → Applications → Applications installées → Vencord Manager → Désinstaller**.

Tes réglages et ton dossier Vencord sont conservés au cas où tu reviendrais.
</details>

<details>
<summary><b>Est-ce que je risque quelque chose avec Discord ?</b></summary>

Vencord est très utilisé, mais les clients modifiés ne sont pas autorisés par les conditions d'utilisation de Discord. Tu l'utilises à tes propres risques.
</details>

Toujours bloqué ? [Ouvre un ticket](https://github.com/smehk/vencord-manager/issues) en décrivant ce que tu vois, avec une capture d'écran de la console.

---

## 🔧 Pour les curieux

<details>
<summary><b>Comment ça marche</b></summary>

- Vencord Manager télécharge **Vencord officiel** depuis [son dépôt](https://github.com/Vendicated/Vencord) dans `Documents\Vencord` (modifiable dans **Paramètres**), puis le compile avec `pnpm build`.
- Il le branche sur Discord avec l'installateur officiel `VencordInstallerCli.exe`, en mode « dev » qui pointe vers ta compilation locale.
- Tes plugins vont dans `src/userplugins` du dossier Vencord.
- Avant chaque mise à jour de Vencord, tes modifications sont mises de côté avec `git stash`, puis réappliquées.
- Toutes les opérations sont protégées par un verrou : deux fenêtres ne peuvent pas modifier le dossier en même temps.
</details>

<details>
<summary><b>Configuration requise</b></summary>

- Windows 10 ou 11, .NET Framework 4.x (inclus dans Windows).
- Microsoft Edge WebView2, préinstallé sur Windows 11 et installé par l'installateur s'il manque. Il ne sert qu'aux effets animés : sans lui, l'application marche, simplement sans effets.
- Git, Node.js LTS et la version de pnpm demandée par Vencord, installés via **winget** au premier lancement s'ils manquent.
</details>

<details>
<summary><b>Emplacements des fichiers</b></summary>

| Quoi | Où |
| --- | --- |
| Application installée | `%LOCALAPPDATA%\Programs\Vencord Manager` |
| Réglages | `%LOCALAPPDATA%\VencordLauncher\preferences.txt` |
| Caches (effets, installateur Vencord) | `%LOCALAPPDATA%\VencordLauncher\` |
| Sources de Vencord | `Documents\Vencord` (par défaut) |
</details>

<details>
<summary><b>Mises à jour automatiques et sécurité</b></summary>

Au démarrage, l'application consulte la dernière version publiée sur [GitHub](https://github.com/smehk/vencord-manager-downloads/releases). Avant de remplacer quoi que ce soit, le fichier téléchargé est vérifié : empreinte SHA-256 fournie par GitHub, taille, nom du produit et numéro de version. En cas d'échec, l'ancienne version est remise en place.
</details>

<details>
<summary><b>Version portable et installation silencieuse</b></summary>

- Chaque [version](https://github.com/smehk/vencord-manager-downloads/releases) propose aussi `VencordManager.exe` : un seul fichier, sans installation.
- Installation silencieuse : `VencordManagerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`.
</details>

---

<div align="center">
<sub>

Vencord Manager n'est affilié ni à Discord ni à Vencord.<br>
Licence [GPL-3.0](LICENSE) · [Composants tiers](THIRD_PARTY_NOTICES.md)

</sub>
</div>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/banner-dark-en.svg">
    <source media="(prefers-color-scheme: light)" srcset="docs/assets/banner-light-en.svg">
    <img src="docs/assets/banner-light-en.svg" width="100%" alt="Vencord Manager: installs Vencord and your plugins into Discord, no terminal, no commands to type">
  </picture>
</p>

<p align="center">
  <a href="https://github.com/smehk/vencord-manager-downloads/releases/latest"><img src="https://img.shields.io/github/v/release/smehk/vencord-manager-downloads?style=flat-square&label=version&color=101013" alt="Latest version"></a>
  <a href="#installation"><img src="https://img.shields.io/badge/Windows-10%20%7C%2011-101013?style=flat-square" alt="Windows 10 and 11"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-101013?style=flat-square" alt="GPL-3.0 license"></a>
</p>

<p align="center"><a href="README.md">Français</a> · <b>English</b></p>

Vencord Manager is a Windows app that installs [Vencord](https://vencord.dev) on Discord and keeps it up to date. It sets up everything it needs, builds Vencord with your plugins and applies it to Discord in one click. You need neither a terminal nor any programming knowledge.

<p align="center">
  <a href="https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe"><b>Download for Windows</b></a>
  ·
  <a href="https://github.com/smehk/vencord-manager-downloads/releases">All versions</a>
</p>

## Preview

Pick your Discord edition on the left, then apply Vencord. The console on the right shows every step.

<p align="center">
  <img src="docs/assets/apercu-en.png" width="100%" alt="Vencord Manager main screen: on the left, the detected Discord editions (Stable, PTB, Canary, Dev) marked Installed and the Apply to Stable button; on the right, the console">
</p>

## Features

<table>
<tr>
<td width="30%"><a href="#installation"><img src="docs/assets/fonctions/installation.svg" width="100%" alt="Git, Node.js and pnpm checked off, then Vencord. See the installation"></a></td>
<td>

### Guided setup

On first launch, the app installs Git, Node.js and pnpm if they are missing, downloads Vencord and builds it.

</td>
</tr>
<tr>
<td width="30%"><a href="#put-vencord-on-discord"><img src="docs/assets/fonctions/appliquer.en.svg" width="100%" alt="The Apply to Stable button. See the steps"></a></td>
<td>

### One button to apply

Vencord is built, then connected to Discord with Vencord's official installer. Discord restarts on its own.

</td>
</tr>
<tr>
<td width="30%"><a href="#add-a-plugin"><img src="docs/assets/fonctions/plugins.svg" width="100%" alt="A folder dropped into the window. See the steps"></a></td>
<td>

### Your own plugins

Drop a plugin file or folder into the window and it is copied to the right place.

</td>
</tr>
<tr>
<td width="30%"><a href="#keep-everything-up-to-date"><img src="docs/assets/fonctions/sauvegarde.svg" width="100%" alt="Changes set aside, then put back. See the steps"></a></td>
<td>

### Backup before updating

Before each Vencord update, your changes are set aside, then put back.

</td>
</tr>
<tr>
<td width="30%"><a href="#troubleshooting"><img src="docs/assets/fonctions/retour.svg" width="100%" alt="An unplugged connector. See the help"></a></td>
<td>

### Undo

One button removes Vencord and returns Discord to its original state.

</td>
</tr>
<tr>
<td width="30%"><a href="#put-vencord-on-discord"><img src="docs/assets/fonctions/editions.svg" width="100%" alt="The Stable, PTB, Canary and Dev editions. See the steps"></a></td>
<td>

### Every edition

The app supports Discord Stable, PTB, Canary and Dev.

</td>
</tr>
<tr>
<td width="30%"><a href="#keep-everything-up-to-date"><img src="docs/assets/fonctions/mise-a-jour.svg" width="100%" alt="A downloaded and checked file. See the steps"></a></td>
<td>

### Automatic app updates

The app looks for new versions every time it opens and offers to install them. The downloaded file is checked before it is installed.

</td>
</tr>
<tr>
<td width="30%"><img src="docs/assets/fonctions/langues.en.svg" width="100%" alt="The language list, with English selected"></td>
<td>

### Four languages

The interface is available in French, English, Turkish and Moroccan Darija.

</td>
</tr>
</table>

## Installation

You need Windows 10 or 11 and the Discord app installed on the PC (not the browser version).

1. Download [`VencordManagerSetup.exe`](https://github.com/smehk/vencord-manager-downloads/releases/latest/download/VencordManagerSetup.exe) and open it.
2. If Windows shows “Windows protected your PC”, click **More info**, then **Run anyway**. This message appears for apps without a paid certificate.
3. Click **Next**, then **Install**. Administrator rights are not required.
4. Leave **Launch Vencord Manager** checked and click **Finish**.

On first launch, the app sets itself up in four steps, shown in the console:

1. Checking required tools
2. Preparing the Vencord folder
3. Installing dependencies
4. Building Vencord

This takes a few minutes. If Windows asks you to allow an installation in the meantime, accept it. The console then shows “Vencord is ready”.

To switch the interface to English, open **Settings** (the button at the bottom left) and pick **English** under the interface language.

## Usage

### Put Vencord on Discord

1. Under **Discord edition**, select your edition (usually **Stable**).
2. Click **Apply to Stable**.
3. If Discord is open, the app asks for permission to close it. Discord then restarts with Vencord.
4. In Discord, turn on your plugins in **User Settings → Vencord → Plugins**.

### Add a plugin

1. Open the **Plugins** tab.
2. Drop the plugin file or folder into the window, or click **Add**, then confirm the copy.
3. Go back to the console and click **Apply to Stable**.

Only add plugins from sources you trust: a plugin has access to your whole Discord.

### Keep everything up to date

- **Vencord and your plugins**: click **Update and apply in one click**.
- **The app**: it checks for a new version every time it opens and offers to install it. You can also check in **Settings → Check for Manager updates**.

### Troubleshooting

<details>
<summary>Discord no longer opens correctly</summary>

In the **Maintenance** section, open **Advanced actions** and click **Remove Vencord from this edition**. Discord returns to its original state. You can apply Vencord again later.
</details>

<details>
<summary>The setup stopped</summary>

Read the red message in the console, then click **Retry setup**. If a tool installation was declined, start it again and accept the Windows prompt.
</details>

<details>
<summary>My Discord edition does not show up</summary>

The app looks for Discord in the usual folder of each edition. Check that the Discord app is installed and that you have opened it at least once, then click the refresh button next to the title.
</details>

<details>
<summary>Uninstall</summary>

First remove Vencord from Discord (see above), then uninstall the app in **Windows Settings → Apps → Installed apps**. Your settings and your Vencord folder are kept.
</details>

<details>
<summary>Silent install and portable version</summary>

- Install without any window: `VencordManagerSetup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`
- Every [release](https://github.com/smehk/vencord-manager-downloads/releases) also offers `VencordManager.exe`, a single file that needs no installation.
</details>

## Customization

The interface is dark, and you can make it your own in **Settings → Appearance & Console**:

- the accent color of the whole app;
- the sidebar title: your own text, an animated style, its size and color;
- an animated console background, from seven patterns, with its color, brightness and a live preview.

<p align="center">
  <img src="docs/assets/personnalisation-en.png" width="100%" alt="Settings, Appearance and Console category: amber accent color, Vencord Manager title in Elastic Mesh style, Crystalized Ball console background with its live preview">
</p>

## Architecture

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/assets/architecture-dark-en.svg">
    <source media="(prefers-color-scheme: light)" srcset="docs/assets/architecture-light-en.svg">
    <img src="docs/assets/architecture-light-en.svg" width="100%" alt="Diagram: Vencord Manager installs Git, Node.js and pnpm (1), clones Vencord from GitHub into Documents\Vencord (2), builds it into dist\patcher.js (3), then the official installer connects it to Discord (4)">
  </picture>
</p>

### How it works

1. **Tools.** On first launch, the app checks Git, Node.js and pnpm, and installs the missing ones.
2. **Source.** It clones the official [Vendicated/Vencord](https://github.com/Vendicated/Vencord) repository into `Documents\Vencord`. The folder can be changed in **Settings**.
3. **Build.** `pnpm install` then `pnpm build` produce `dist\patcher.js`. Your plugins are built along with it, from `src\userplugins`.
4. **Apply.** The official installer `VencordInstallerCli.exe` points Discord to that file, then the app checks the result and restarts Discord.

Steps 1 and 2 only happen on first launch. Steps 3 and 4 run on every click on **Apply**.

Only one operation can change the Vencord folder at a time, even with several windows open. Before an update, your local changes are set aside with `git stash`, then reapplied.

<details>
<summary>File locations</summary>

| What | Where |
| --- | --- |
| Installed app | `%LOCALAPPDATA%\Programs\Vencord Manager` |
| Settings | `%LOCALAPPDATA%\VencordLauncher\preferences.txt` |
| Caches (effects, Vencord installer) | `%LOCALAPPDATA%\VencordLauncher\` |
| Vencord source | `Documents\Vencord` (default) |
</details>

<details>
<summary>Requirements</summary>

- Windows 10 or 11, with .NET Framework 4 (included in Windows).
- Microsoft Edge WebView2, only for the animated effects. It comes preinstalled on Windows 11, and the installer adds it if it is missing. Without it, the app works, just without effects.
- Git, Node.js and the pnpm version Vencord asks for, installed on first launch if missing.
</details>

## Report a problem

Open an [issue](https://github.com/smehk/vencord-manager/issues) describing what you were doing, what you expected and what happened. Attach a screenshot of the console and mention your Windows version and the Discord edition involved.

## License

Vencord Manager is released under the [GPL-3.0](LICENSE) license. Some components keep their author's license, such as the animated effects from React Bits and the Microsoft WebView2 libraries: details are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Vencord Manager is not affiliated with Discord or Vencord. Modified clients are not allowed by Discord's terms of service: use it at your own risk.

# Vencord Manager

Application Windows pour préparer et appliquer les plugins Vencord à Discord.

## Télécharger

Télécharge **VencordManager.exe** depuis la [dernière version](https://github.com/smehk/vencord-manager/releases/latest). Ouvre l’exécutable. Les prochaines mises à jour du Manager seront proposées dans sa barre de titre.

## Publier une version

1. Mets à jour les deux numéros de version dans `launcher/AssemblyInfo.cs` (par exemple `1.0.1.0`).
2. Lance `Tester Vencord Manager.cmd`, puis compile avec `& .\launcher\Build.ps1 -OutputPath .\VencordManager.exe`.
3. Sur GitHub, publie une release avec le tag correspondant (par exemple `v1.0.1`) et joins le fichier **VencordManager.exe**.

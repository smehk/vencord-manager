# Composants tiers

Le code de Vencord Manager est sous licence GNU GPL v3 (voir [`LICENSE`](LICENSE)). Les éléments ci-dessous viennent d'autres auteurs. Ils gardent leur propre licence, qui prime sur la GPL pour ces fichiers.

## React Bits — effets animés

- **Source** : [reactbits.dev](https://reactbits.dev), par David Haz. Révision utilisée : voir `launcher/Effects/revision.txt`.
- **Licence** : MIT + Commons Clause. Texte complet : [`launcher/Effects/LICENSE.md`](launcher/Effects/LICENSE.md).
- **Fichiers** : les dossiers de composants de `launcher/Effects/` (ASCIIText, CRTWarp, CrystalizedBall, ElasticMesh, GlitchText, HoloMosaic, MicroSlats, NeonGlyphs, ParticleText, PlasmaWave, ShapeWaves), leur version compilée dans `launcher/Effects/scene.html`, et `launcher/ElasticSlider.cs`, qui adapte le composant Elastic Slider en WPF.
- **Ce que ça implique** : ces composants sont utilisés ici comme partie d'une application, ce que la licence autorise. Il est interdit de les vendre, de les sous-licencier ou de les redistribuer seuls (même portés vers un autre langage). Si tu réutilises ce dépôt, cette restriction s'applique aussi à toi pour ces fichiers.

- **Modifications** : dans `ElasticMesh.jsx`, chaque lettre a son propre maillage et se déplace séparément. `ParticleText.jsx`, `ASCIIText.jsx` et `GlitchText.jsx` sont adaptés aux petits titres et reviennent à un état immobile.

## Uiverse : dossier animé

- **Source** : [uiverse.io/Cobp/mighty-pig-13](https://uiverse.io/Cobp/mighty-pig-13), par Cobp (Fabio Cobb).
- **Fichier** : `launcher/FolderArt.cs`, qui adapte le dessin et son animation en WPF.
- **Licence** : MIT.

> Copyright - 2026 Cobp (Fabio Cobb)
>
> Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:
>
> The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.
>
> THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.

## Microsoft WebView2 SDK

- **Fichiers** : `launcher/Effects/sdk/` (`Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.Wpf.dll`, `WebView2Loader` x86/x64/arm64).
- **Licence** : licence BSD de Microsoft, qui autorise la redistribution. Voir [`launcher/Effects/sdk/LICENSE.txt`](launcher/Effects/sdk/LICENSE.txt) et [`launcher/Effects/sdk/NOTICE.txt`](launcher/Effects/sdk/NOTICE.txt).
- L'installateur télécharge le *WebView2 Runtime* de Microsoft seulement s'il manque sur le PC.

## Bibliothèques JavaScript intégrées à `scene.html`

| Paquet | Version | Licence |
|---|---|---|
| react, react-dom, scheduler | 18.3.1 / 0.23.2 | MIT, © Meta Platforms, Inc. et ses affiliés |
| ogl | 1.0.11 | The Unlicense (domaine public) |
| vgpu | 0.3.1 | MIT, © 2025 Vercel, Inc. |

`esbuild` (MIT) sert seulement à la compilation. Il n'est pas inclus dans l'application.

## Vencord et Discord

Vencord Manager télécharge [Vencord](https://github.com/Vendicated/Vencord) (GPL-3.0) depuis son dépôt officiel au moment de l'installation. Il n'en contient pas de copie. Ce projet n'est affilié ni à Vencord ni à Discord.

# Composants tiers

Le code de Vencord Manager est sous licence GNU GPL v3 (voir [`LICENSE`](LICENSE)). Les éléments ci-dessous viennent d'autres auteurs. Ils gardent leur propre licence, qui prime sur la GPL pour ces fichiers.

## React Bits — effets animés

- **Source** : [reactbits.dev](https://reactbits.dev), par David Haz. Révision utilisée : voir `launcher/Effects/revision.txt`.
- **Licence** : MIT + Commons Clause. Texte complet : [`launcher/Effects/LICENSE.md`](launcher/Effects/LICENSE.md).
- **Fichiers** : les dossiers de composants de `launcher/Effects/` (ASCIIText, CRTWarp, CrystalizedBall, ElasticMesh, GlitchText, HoloMosaic, MicroSlats, NeonGlyphs, ParticleText, PlasmaWave, ShapeWaves, Shuffle, TechText), leur version compilée dans `launcher/Effects/scene.html`, et `launcher/ElasticSlider.cs`, qui adapte le composant Elastic Slider en WPF.
- **Ce que ça implique** : ces composants sont utilisés ici comme partie d'une application, ce que la licence autorise. Il est interdit de les vendre, de les sous-licencier ou de les redistribuer seuls (même portés vers un autre langage). Si tu réutilises ce dépôt, cette restriction s'applique aussi à toi pour ces fichiers.

## Microsoft WebView2 SDK

- **Fichiers** : `launcher/Effects/sdk/` (`Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.Wpf.dll`, `WebView2Loader` x86/x64/arm64).
- **Licence** : licence BSD de Microsoft, qui autorise la redistribution. Voir [`launcher/Effects/sdk/LICENSE.txt`](launcher/Effects/sdk/LICENSE.txt) et [`launcher/Effects/sdk/NOTICE.txt`](launcher/Effects/sdk/NOTICE.txt).
- L'installateur télécharge le *WebView2 Runtime* de Microsoft seulement s'il manque sur le PC.

## Bibliothèques JavaScript intégrées à `scene.html`

| Paquet | Version | Licence |
|---|---|---|
| react, react-dom, scheduler | 18.3.1 / 0.23.2 | MIT, © Meta Platforms, Inc. et ses affiliés |
| gsap, @gsap/react | 3.13.0 / 2.1.2 | GSAP Standard « no charge » License, <https://gsap.com/standard-license> |
| ogl | 1.0.11 | The Unlicense (domaine public) |
| vgpu | 0.3.1 | MIT, © 2025 Vercel, Inc. |

`esbuild` (MIT) sert seulement à la compilation. Il n'est pas inclus dans l'application.

## Vencord et Discord

Vencord Manager télécharge [Vencord](https://github.com/Vendicated/Vencord) (GPL-3.0) depuis son dépôt officiel au moment de l'installation. Il n'en contient pas de copie. Ce projet n'est affilié ni à Vencord ni à Discord.

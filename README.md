# Vystřihovánky

Jednoduchý nástroj pro Windows na snímky obrazovky a jejich rychlé úpravy – náhrada Výstřižků (Snipping Tool) bez instalace a bez závislostí.

## Funkce

- **Zachycení:** oblast, celá obrazovka, aktivní okno, výběr okna, volný tvar, opakování poslední oblasti, kapátko barvy; volitelné zpoždění a kurzor ve snímku.
- **Globální klávesové zkratky** (výchozí PrintScreen a kombinace s ním). Klávesy, které si drží systém, zachytí záložní klávesová zádrž.
- **Editor:** pero, zvýrazňovač, čára, šipka, obdélník, elipsa (i vyplněné), text, číslované značky, rozmazání, oříznutí, otočení, zpět/znovu, lupa, více výstřižků v záložkách.
- **Vrstvy obrázků:** do výstřižku lze vložit další obrázek (Ctrl+V ze schránky, ze souboru nebo přetažením). Zůstane samostatnou vrstvou – jde přesouvat, měnit mu velikost i smazat.
- **Velikost plátna** (Ctrl+E): rozšíření či zmenšení plochy s volbou ukotvení. Je-li vkládaný obrázek větší než plátno, program nabídne rozšíření na jeho velikost nebo tak, aby se vešly oba.
- Uložení do PNG/JPG/BMP/GIF, kopie do schránky, tisk. Běží v oznamovací oblasti.

## Sestavení

Stačí Windows – překládá se kompilátorem C#, který je součástí .NET Framework 4.x:

```powershell
.\build.ps1          # Vystrihovanky.exe
.\build.ps1 -Test    # navíc tests\Vystrihovanky.Test.exe se samotestem
```

Samotest: `tests\Vystrihovanky.Test.exe --selftest <složka>` zapíše `log.txt` a snímky oken.

Hotové sestavení je ke stažení v sekci [Releases](../../releases) (po zavedení podepisování přes SignPath podepsané).

## Spouštěč pro nepodepsané sestavení

Vlastní nepodepsané sestavení může Windows (Inteligentní řízení aplikací) zablokovat. Pro vývoj je přiložen spouštěč `Vystrihovanky.cmd` / `Vystrihovanky.ps1`, který program načte přes PowerShell. U podepsaného vydání není potřeba.

## Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

- Committers and reviewers: [horakmartin](https://github.com/horakmartin)
- Approvers: [horakmartin](https://github.com/horakmartin)

Každé podepsané vydání je sestaveno z tohoto repozitáře workflow GitHub Actions ([build.yml](.github/workflows/build.yml)) a podpis schvaluje správce projektu.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

Program nic neodesílá po síti. Snímky ukládá jen tam, kam určíte, nastavení drží v souboru `Vystrihovanky.ini` (vedle programu, případně v `%APPDATA%\Vystrihovanky`).

## Licence

[MIT](LICENSE)

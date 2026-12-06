# Architektūros dokumentas

**Projektas**  [Projekto pavadinimas. Kam skirta sistema ir kokį darbą ji padeda atlikti?]

> Tekstą laužtiniuose skliaustuose pakeiskite savo atsakymais. Jei įrodymas yra kode, teste ar README, pateikite nuorodą į konkrečią vietą. Prieš pateikdami pašalinkite pildymo pastabas ir nereikalingas eilutes. README įrašykite nuorodą į užpildytą dokumentą.

## Projektavimas galutinėje sistemoje

**Naudotojo veiksmas**  [Pasirinkite vieną veiksmą, kuriame pagrindinis modulis naudoja III etapo sprendimą. Kas atlieka veiksmą, kokia įvestis pateikiama ir kokį rezultatą grąžina veikianti sistema?]

### Sistemos schema

[Pritaikykite šį eskizą savo sistemai arba įterpkite savo schemą. Rodyklėmis pažymėkite savo scenarijaus duomenų kelią. Įrašykite, kokie duomenys perduodami ir kur taikoma sprendimą lemianti taisyklė.]

```mermaid
flowchart LR
    N["Naudotojas"] --> S["Sąsaja"]
    S --> A["API"]
    A --> M["Pagrindinis modulis"]
    A --> D[("Duomenų saugykla")]
```

| Komponentas schemoje | Atsakomybė šiame scenarijuje | Vieta galutiniame kode |
| --- | --- | --- |
| [Komponentas] | [Ką jis gauna, ką nusprendžia arba perduoda toliau?] | [Failas ir funkcija ar klasė] |

**Pasirinkimas ir jo pagrindimas**  [Parodykite kodo vietą, kurioje priėmėte svarbų projektavimo sprendimą. Kokią priklausomybės ar kodo keitimo problemą jis išsprendė? Jei pasirinkote OOP, SOLID principą ar šabloną, paaiškinkite jo naudą. Taip pat galite pagrįsti paprastesnį sprendimą.]

**Nedidelis pakeitimas ir testas**  [Kokį konkretų šio sprendimo elgesį pakeistumėte? Kur keistumėte kodą? Nurodykite testo įvestį ir laukiamą rezultatą po pakeitimo.]

> Pildymo pavyzdys. Rezervavimo modulis dabar atmeta ir paskutinę leidžiamo laikotarpio dieną. Kad ją įtraukčiau, rezervavimo taisyklėje pakeisčiau ribos palyginimą. Jei kliento nustatymas yra 7 dienos, gegužės 1 d. vykdomas testas turėtų leisti rezervuoti gegužės 8 d., o gegužės 9 d. rezervaciją atmesti.

> Per gynimą paleiskite II etapo testus ir parodykite, kad pagrindinė funkcija tebeveikia. Jei kuris nors testas patikrina ir čia aprašytą sprendimą, nurodykite jo vietą bei ką konkrečiai jis įrodo.

## Pagrindinis kokybės atributas

> Visiems 5 baziniams balams pakanka vieno įrodyto kokybės atributo ir vietoje konteineriuose veikiančios sistemos, jei įvykdyti ir kiti kriterijai.

**Atributas ir įgyvendintas sprendimas**  [Kurį atributą tikrinate ir kodėl jis svarbus naudotojui ar sistemą prižiūrinčiam žmogui? Koks sprendimas kode turėjo padėti pasiekti tikslą ir kaip jis veikia?]

**Pakartojamas bandymas**  [Nurodykite veiksmą, aplinką, pradinius duomenis ir rezultatui svarbias sąlygas. Įrašykite komandą ar bandymo žingsnius arba pateikite nuorodą į juos.]

| Sėkmės kriterijus | Faktinis rezultatas | Išvada ir įrodymas |
| --- | --- | --- |
| [Kokį tikslą nustatėte prieš bandymą?] | [Ką išmatavote arba stebėjote?] | [Palyginkite rezultatą su tikslu. Ar jį pasiekėte? Kur rasti matavimo, testo ar pakeitimo rezultatą?] |

> Pildymo pavyzdys. Plečiamumo kriterijus – pridėti kainodaros taisyklę nekeičiant esamų taisyklių. Kodo pakeitimų palyginimas rodo, kad esamų taisyklių failai nepakeisti, o testų išvestis patvirtina, kad jų elgesys išliko toks pats.

## SaaS veikimas ir paleidimas

**Prisijungimas ir klientų izoliacija**  [Kur serveris tikrina prisijungusio naudotojo teisę skaityti ir keisti įrašą? Kas įvyko, kai A organizacijos naudotojas užklausoje nurodė B organizacijos įrašo identifikatorių ir pabandė jį perskaityti bei pakeisti?]

**Rolės**  [Pasirinkite vieną veiksmą. Kur serveris tikrina rolę? Kokį rezultatą gavote su veiksmą atlikti galinčia role ir kokį – su teisių neturinčia role?]

**Kliento konfigūracija**  [Kurį A organizacijos nustatymą pakeitėte? Palyginkite to paties veiksmo rezultatą A ir B organizacijose. Kas parodo, kad pakeitimas paveikė tik A?]

**API užklausa**  [Pagal vieną užklausą paaiškinkite, iš kur API gauna jai reikalingus duomenis. Kodėl užklausą galėtų aptarnauti ir kitas serverio procesas, neturintis ankstesnės užklausos savo atmintyje?]

**Vietinis paleidimas**  [Nurodykite vieną README komandą, kuri po pradinio paruošimo paleidžia sistemą konteineriuose. Kur aprašytas paruošimas ir kaip konteineriai gauna konfigūraciją iš aplinkos kintamųjų?]

## Architektūros dokumentas ir AI

> Galutinę schemą, komponentų atsakomybes ir duomenų kelią pateikite prie pirmame skyriuje nagrinėjamo scenarijaus. Čia palyginkite įgyvendintą architektūrą su pradiniu projektu.

### Kas pasikeitė nuo I etapo ir kodėl

**Pradinis projektas**  [Nuoroda į I etapo dokumentą ar jo skyrių.]

| I etapo planas | Galutinis sprendimas | Pakeitimo priežastis ir pasekmė |
| --- | --- | --- |
| [Ką planavote?] | [Kaip tai įgyvendinta?] | [Kodėl keitėte sprendimą ir kokį poveikį pastebėjote? Jei keitėte kokybės atributą ar jo tikslą, paaiškinkite ir šį pokytį.] |

**Jei esminių pakeitimų nebuvo**  [Vietoje lentelės nurodykite, kuris pradinis sprendimas pasiteisino ir kuo remdamiesi taip sprendžiate.]

### AI panaudojimas

[Ar naudojote AI programuodami, rašydami testus ar dokumentaciją? Jei nenaudojote, pakanka tai parašyti ir pašalinti lentelę.]

| Įrankis ir užduotis | Kas sugeneruota ir panaudota | Ką atmetėte ar perrašėte ir kodėl | Kaip patikrinote |
| --- | --- | --- | --- |
| [Įrankis, užduotis] | [Pasiūlymas ir panaudota dalis] | [Ką nusprendėte ir kodėl?] | [Bandymas ar peržiūra ir rezultatas] |

**AI kaip sistemos funkcija**  [Jei pagrindinis modulis naudoja AI, kur jo atsakymas lemia sistemos sprendimą? Kaip tikrinamas atsakymas ir kas vyksta, jei jis netinkamas?]

## Papildomų balų įrodymai

> Palikite tik tas galimybes, kurias demonstruosite. Prie kiekvienos nurodykite faktinį rezultatą ir kur jį galima patikrinti. Įskaitomos dvi geriausiai įvertintos galimybės, iš viso iki 2 balų. Jei bandymas bendras keliems kriterijams, įvardykite, ką jis įrodo kiekvienu atveju.

**Mobilioji aplikacija** – [Kokį scenarijų atlikote telefonu ar emuliatoriumi per projekto API? Kaip programėlė parodė klaidą ar konfliktą?]

**Diegimas debesyje** – [Kokią užklausą ir scenarijų parodėte debesyje? Kaip pakartoti diegimą?]

**AI pagrįsta pagrindinė funkcija** – [Pagal kokį kriterijų vertinote realaus modelio atsakymus? Kur rasti projekto pavyzdžius, rezultatus ir pakartojamą netinkamo atsakymo patikrą? Ką rezultatai rodo apie patikimumą?]

**Antras kokybės atributas** – [Pasinaudokite pagrindinio atributo bandymo struktūra. Kokį atskirą tikslą tikrinote ir ką įrodo rezultatas?]

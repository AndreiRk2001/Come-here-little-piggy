# TODO (lista din feedback; nimic nu e făcut încă, doar notat)

Cum se lucrează: bifarea (x) sau editarea fișierului NU pornește nimic. Lucrul începe când spui "go" în chat (sau apeși butonul "Go" de la sfârșitul mesajului meu). Poți scrie "go la 1, 5, 9" sau "go blow".

Marcaj: [ ] de făcut, [?] trebuie clarificat înainte, [test] doar de testat.

<details>
<summary><b>Lobby și conectare</b></summary>

- [x] (făcut, neverificat vizual) Ecranul de alegere: în stânga „THE WOLF" singur, în dreapta „PIGS" cu cele 3 opțiuni, fiecare grup într-un panou cu titlu. Compilat, 0 erori; aspectul pe ecran nu l-am văzut.
- [x] (făcut, verificat) În lobby nimeni nu se mișcă până nu începe meciul. Interpretat „până alege lumea” ca „până începe meciul”: cu lobby plin (4 jucători) începe imediat ce aleg toți; cu mai puțini, după vot. Testat: gazda a ales lupul și rămâne înghețată (frozen=True), după ce toți aleg meciul începe și se deblochează (frozen=False).
- [x] (testat local, nu pe Relay) „Taken”: fiecare client vede ocupate opțiunile celorlalți și liberă pe a lui (testat cu 3 clienți, 3 ecrane). Pe Relay real nu am testat; folosește aceeași replicare (NetworkVariable), deci probabil la fel.

</details>

<details open>
<summary><b>Lup, slash, hitbox</b></summary>

- [x] Lupul nu mai poate trece de ceață (făcut): ținut cu 2,4 m în spatele graniței ziua, ca să stea cu ochii în spatele benzii de ceață (verificat: pus 0,2 m în afara graniței, relocat la 3,2 m în spate). Setarea: ForestZone.wolfInset.
- [x] Cât timp lupul își umple sau suflă blow-ul, nu poate schimba slotul (SLASH/BLOW), nici cu rotița (verificat prin cod pe lupul real).
- [x] Conul de blow: baza finală cu 15% mai mică (rază 5,2 m, era 6,14 m), 10,25 m în față pe axă, lungime 11,5 m, deschidere 27°.
- [test] Veverița nu se prinde uneori cu slash, deși lovitura e fix pe ea. S-a stricat hitbox-ul?
- [test] Hitbox în general: uneori un hit fix pe veveriță nu se înregistrează.
- [test] Porcii nu pot fi loviți uneori de lup, deși slash-ul e pe ei (raportat de jucători în test). De verificat pe client real, cu latență.

</details>

<details open>
<summary><b>Veverițe</b></summary>

- [x] (făcut, verificat) Veverițele nu mai trec prin ceață: rămân la cel puțin 3 m în spatele graniței (măsurat 3,1 la 3,7 m în 55 s de mers).
- [x] (rezolvat 1.01.2027, vezi rândul „Veverițele rămân doar unde ajunge lupul") [?] Veverițele nu trebuie să iasă din spatele cetii (marginea lumii) și par buguite. De clarificat ce se vede exact.
- [ ] Veverițele sunt colectabile doar ziua.

</details>

<details>
<summary><b>Construcții</b></summary>

- [x] Repair (făcut): R (ținut) repară piesa ta avariată oricând te uiți la ea, fără ciocan selectat; promptul apare și el fără ciocan. Neverificat pe ecran (am schimbat condițiile, nu am testat interactiv).
- [x] (tăiat) Testul „a dispărut repair-ul?": problema a fost identificată și rezolvată de tine pe 25.12. Nu mai e de testat.

</details>

<details open>
<summary><b>Aspect / UI</b></summary>

- [x] Flash alb atenuat (făcut): porc, construcții și veveriță flashează acum gri deschis (0,6) în loc de alb pur. Neverificat vizual.
- [x] Porcii cu 10% mai mici (făcut, verificat numeric): colider 1,8 m înălțime (era 2,0), rază 0,45 (era 0,49), model scalat 0,9, ochii la 1,53 m (era 1,70). Lupul neschimbat (3,4 m). Valoarea e în Inspector: pigBodyScale.
- [x] (înlocuit de panoul BUFFS deasupra barei de foame, vezi Construcții) Meniu de buff-uri.
- [ ] [DISCUȚIE] Porcii au nevoie de ceva cu care scalează (progresie/buff-uri permanente). De stabilit împreună.
- [x] (făcut, testat prin numere) Tasta F4: cerc vizibil care arată raza de hit a slash-ului (în locul vederii F3 cu cutii, care nu se înțelege). Cercul e în jurul lupului. F3 rămâne (la latitudinea mea, dacă ajută la teste).
- [x] (făcut, testat prin numere) Tasta F5: con de probă al blow-ului, vizibil MEREU în fața lupului cât timp e pornit (chiar fără să dai blow), iar la a doua apăsare dispare. Scop: să vezi exact cât de mare e blow-ul și unde se oprește (ce blochează conul).

</details>

<details>
<summary><b>Ciclu zi/noapte</b></summary>

- [x] Ziua 5 minute, noaptea 3 minute (făcut, verificat: faza de noapte a durat 180 s). CLAUDE.md și GAME_DESIGN.md actualizate.

</details>

<details>
<summary><b>Mișcare</b></summary>

- [x] Copaci (făcut): trunchiul are acum un vârf ascuțit (MeshCollider din cod, con de 65°) și TrunkSlide împinge jucătorul în lături dacă ajunge pe vârf. Verificat pe pigul real: lăsat exact peste vârf și lateral, ajunge jos (y=1,08). Cauza reală: capsula trunchiului avea vârf rotunjit pe care se putea sta la 4,2-7,7 m; o piatră (până la 3,9 m) + săritura de 1,2 m ajungea acolo. Coroana și frunzele neschimbate. Neverificat: cum se simte la mers pe lângă copaci.
- [x] Uncrouch sub acoperiș (făcut): jucătorul rămâne ghemuit cât timp corpul în picioare ar atinge ceva solid. Testat pe pigul real: cu Ctrl eliberat sub un tavan la 1,4 m rămâne ghemuit (înălțime 1,0), iar după ce tavanul dispare se ridică (2,0). Același cod e și la lup, dar neîncercat separat pe lup.

</details>

<details open>
<summary><b>Lup: feel și abilități</b></summary>

- [x] „Super sprint" se numește TURBO în UI, doar pentru moment (se poate schimba oricând; alte idei: DASH, RUSH, GALLOP, POUNCE, HUNT, SURGE).
- [ ] Când lupul dă slash primește slow: adăugăm un mic screen shake la slash.
- [ ] [DISCUȚIE] Lupul vs. etajul 2: porcii se urcă la etajul 2 (pe scară), iar lupul sare să dea hit dar uneori nu ajunge. De găsit cum poate lovi etajul 2 (lupul pe scară? sau reach mai mare/săritură ajutată?). Se decide după ce vedem ce se simte bine; scara pentru lup rămâne o opțiune.

</details>

<details open>
<summary><b>Audio</b></summary>

- [ ] Muzică (zi/noapte). Trebuie căutată sau făcută de tine; poate facem sunete proprii împreună și le edităm.
- [ ] Sunete: hit pe porc/zid/veveriță, pași, ambient.

</details>

<details open>
<summary><b>Tutorial</b></summary>

- [ ] Tutorial scurt la începutul zilei 1, ca indicii pe ecran, de exemplu „Find hay, wood or stone to build your house". Stil: balon de benzi desenate ca în desenul tău, care arată spre resursa din lume (grămada de fân + „Hay"), doar în prima zi, aproximativ primul minut, ca jucătorii să învețe ce sunt resursele. Același tip de balon pentru lemn și piatră.

</details>

<details open>
<summary><b>Pentru mai târziu</b></summary>

- [ ] Ecran de final cu statistici (mai târziu).
- [ ] Indicator permanent de obiectiv pe ecran: NU acum, ecranul e prea plin.

</details>

<details>
<summary><b>Meniu (Esc)</b></summary>

- [x] Scos butonul „?" și GRAPHICS+F10 din colțul stânga jos: graphics și controalele se fac doar din Options. HOW TO PLAY e acum în Options.
- [x] (făcut, testat prin logică; neverificat vizual) Buton OPTIONS în meniul de pauză, cu 3 secțiuni: Graphics, Controls, General (General: master audio și mouse sensitivity). Graphics = exact ca acum (preset HIGH/MEDIUM/LOW); Controls = exact lista de acum.

</details>

<details>
<summary><b>Blow</b></summary>

- [x] Blow distruge acum și tufișurile goale din con (nu doar pe cele cu porc). Verificat pe host și client: 1 din 18 eliminat, sincronizat.
- [x] F5 con de probă (făcut, compilat; neverificat vizual de tine). Conul nu mai e tăiat de sol: ochiul lupului e la 3 m, iar jumătatea de jos se oprea la 1,1 m de gură (16 din 28 raze tăiate); acum 28/28 la 9 m, iar un zid tot îl taie.
- [x] Blow: cercul final cu 5% mai mic (rază 6,14 m, era 6,47) și cu 1 m mai în față (7,25 m pe axă, era 6,25). Lungime 9,5 m, deschidere 40,3°.
- [x] Blow (a doua variantă, desenul 2): cercul final la 9,25 m pe axă (2 m mai departe), rază 6,14 m, lungime 11,1 m, deschidere 33,6°. [?] Dacă vrei și zona mai mare, ridic raza.
- [x] F4 a devenit două sfere în jurul lupului (roșu 2,92 m din ochi = slash; galben 1,2 m = zona de aproape).
- [x] Blow concluzionat (testat rigoros pe server, cu 4 jucători, noaptea). Rezultate: porc în con împins 1,9 m (cel mult); porc lângă con: 0; porc după zid: 0; tufiș gol în con: distrus (și la client); tufiș după zid sau în afara conului: neatins; porc ascuns: scos afară, tufiș distrus, porc împins 1,8 m; fân -29 viață din 80; lemn -11 din 150; piatră 0. Nu am verificat vizual cum arată conul.


</details>

<details>
<summary><b>Mere de aur și augmentări pentru porci</b></summary>

- [x] Fix hover: textul „or join with a code", CREATIVE MODE, FPS counter și HUD-ul nu mai schimbă culoarea sub mouse (hover/active = culoarea normală). Neverificat vizual cu mouse-ul real.
- [x] Eroarea „invalid environment name provided": proiectul Unity Cloud rămăsese legat de „labubu" (arhivat). Re-legat la „Come here little piggy" + `SetEnvironmentName("production")`. **Verificat:** Host online în Editor dă cod (DJ8HLF). Neverificat: build pe alt PC.
- [x] Conul de blow cu 30% mai puțin opac (`blowTintSoft` 0.056).
- [x] Mere de aur (`GoldenApples`): max 2 pe zi (șanse 0/1/2 = 20/40/40%), doar ziua, dispar noaptea, E ținut ca la floare. **Verificat:** spawn pe host, număr 1.
- [x] Carduri de augmentare (`PigPerks`): 3 carduri după 0.5 s, GIVE UP, fără timeout. Efecte: BIGGER ROCK (piatră ×1.7, +2 s stun, cooldown ×2), SMALLER (−25% corp+hitbox), FASTER GATHERING (−10% timp), SLOW HUNGER (−15%), QUICK REPAIR (3 s), LIGHT FEET (+6% viteză). **Verificat numeric:** oferta apare (carduri 5,4,1), scară 0.9→0.675, cooldown 5→10, înălțime 1.8→1.35. **Neverificat:** aspectul cardurilor pe ecran, click/taste 1-3, gathering/hunger/repair în joc, lupta cu piatra mare, afișarea în panoul V.
- [x] Mărul de aur crește acum în pom (loc extra de ramură: merele normale nu scad, 90 normale + 2 de aur), auriu cu lumină. Cade singur după 12–30% din zi sau e doborât cu piatra; cade ca un măr normal, stă pe jos până la sfârșitul zilei, apoi dispare. **Verificat (host):** 92 sloturi (90 normale + 2), activare, doborât cu piatră, cade și aterizează, mâncat → oferta de carduri se deschide. **Neverificat:** aspectul auriu/lumina în joc, căderea naturală după timp, dispariția la noapte.

</details>

<details open>
<summary><b>Stone throw: de îmbunătățit (cercetare, de decis)</b></summary>

- [ ] Idei găsite (forumuri/devlog-uri, nu un standard): **1)** linie de traiectorie în timpul încărcării (simulezi arcul cu gravitația și îl desenezi cu LineRenderer) sau măcar un punct de aterizare; **2)** aim assist mic (dacă ținta e la <~30° de cruce, corectează ușor spre ea, ca în Pistol Whip); **3)** putere independentă de viteza de mers (la noi deja e); **4)** încărcare cu feedback clar (bară/sunet crescând) ca să se simtă „arc întins"; **5)** zoom cu click dreapta mai util: acum nu dă precizie, doar FOV și mouse mai lent; **6)** atenție: încărcarea adaugă delay, deci timpul de încărcare să rămână scurt (acum 1 s).
- Surse: [Improving grabbing and throwing](https://eden-dev.itch.io/3d-game-project/devlog/735663/improving-grabbing-and-throwing-game-mechanic), [Previewing object trajectory (Unity forum)](https://discussions.unity.com/t/previewing-object-trajectory/67172), [Predicting trajectories with physics simulations](https://medium.com/nerd-for-tech/unity-physics-predicting-trajectories-with-physics-simulations-e374fe67be56), [Input scheme for throwing](https://discussions.unity.com/t/input-scheme-for-throwing-items-in-top-down-2d-game/651211), [Trajectory Toss (GitHub)](https://github.com/DavianMachete/Trajectory-Toss).

</details>

<details open>
<summary><b>De adăugat (cerut pe 27.12.2026, nimic făcut încă)</b></summary>

- [ ] [TBD] Upgrade-urile porcilor: la test, jucătorii n-au găsit niciun măr de aur pe jos, doar în pom, necopt, și l-au doborât degeaba. Trebuie o diferență clară între „măr de aur" și „măr roșu care se coace" (alt aspect, un indiciu de la distanță). Idee: skill tree simplu, iar la fiecare noapte supraviețuită primești 5 puncte. Lupul face 3 upgrade-uri pe zi, iar porcii aproape niciunul.
- [ ] Building: un porc poate construi un acoperiș dacă e atașat de alt acoperiș cu perete (max 1 în lateral). [DE LĂMURIT cu utilizatorul]
- [x] (1.01.2027, **compilat, 0 erori; netestat în joc**) Blana (fur) luată din peșteră nu mai începe să fie folosită instant: merge în slotul 4 (`ServerGiveFur`), o pui cu tasta 4, iar timpul curge doar cât o porți; textul de pe ecran spune asta.
- [ ] Floarea de HP: dacă ești la HP maxim, buff-ul doar se pierde (se scurge), nu se păstrează. **(1.01.2027: în `Health.Update` vindecarea rămasă deja așteaptă la viață maximă, deci pare rezolvat; netestat în joc, de confirmat de tine.)**
- [ ] [TBD, poate genera grief] Porcii pot sparge structurile altui porc, dar durează mai mult (~10 s).
- [ ] Lovitură melee cu ciocanul (poate barosul de demolare), cu cooldown mare, ca să nu poată fi spammată.
- [ ] [TBD] Cu târnăcopul poți sparge butoaiele și primești o resursă random.
- [x] (1.01.2027, **compilat, 0 erori; NETESTAT în joc**) Efect când ești lovit: flash roșu pe marginile ecranului (0,5 s, mai puternic la lovituri mari) plus un mic shake al camerei (rotație la porc, poziție la lup), doar pe ecranul celui lovit și doar la lovituri de cel puțin 5 HP (`HitScreenFlash`, `FirstPersonController.HitShake`). Valorile sunt în Inspector pe HitScreenFlash (PROVISIONAL).
- [ ] Balansare: acum jocul e foarte în favoarea lupului, el câștigă cel mai mult, iar porcii mor mereu.

</details>

<details open>
<summary><b>Din playtest-ul prin Relay (discutat pe 31.12.2026, nimic făcut încă)</b></summary>

- [ ] Idee pentru după playtest (nedecisă): lupul sparge mingile de foc cu slash. Blow-ul rămâne singurul care stinge focul.
- [ ] (1.01.2027, **PROBĂ, testată în Editor, host + clienți locali; NETESTAT pe Relay și în build**) Pereți cu aspect nou (`WallLook`, `WallDebris`): lemn din scânduri, fân din snopi legați cu sfoară, piatră din blocuri. Pe măsură ce scade HP-ul crapă, fac găuri, cad; la reparat revin. Piatra (cerut de tine): doar 4-6 blocuri întregi, răspândite, cad; restul se crapă, peretele rămâne în picioare. **Decis:** prin găuri doar se vede. **Verificat:** aceleași găuri pe host și pe client, nimic nu trece prin găuri (coliziunea a rămas un singur bloc), reparat, flash la lovitură, spart, căzut când dispare foundation-ul, cioburile cad și dispar pe host și pe client, FPS (40 de ziduri de piatră: 120, față de 63 înainte de unirea bucăților și 81 cu cutiile vechi; cel mult 100 de cioburi în scenă). **Neverificat:** sacadarea la 10 ziduri sparte deodată (un cadru de ~130 ms), cum arată flash-ul/tonul de la blow, un jucător care intră mai târziu, slash real prin gaură. Restul pieselor și ghost-ul: făcute, vezi rândul „Toate piesele de build în stilul rustic”.
- [x] (1.01.2027, **testat în Editor, singur și host + 3 clienți locali; NETESTAT în build, la 1080p și pe un PC slab**) LOD la copaci: de la 30 m se desenează un copac mai simplu, de la 60 m unul și mai simplu, iar umbrele doar până la 62 m (`ForestGenerator`, „Generate Mesh LODs” pe modele). Triunghiuri pe cadru: 5,8 -> 2,4 milioane. **FPS pe PC-ul tău: neschimbat** (singur ~400; cu 4 jocuri 156 înainte, ~150 după): aici limita e procesorul, nu placa video.
- [x] (1.01.2027, **testat în Editor, host + clienți locali; NETESTAT pe Relay, în build, cu mouse și tastatură reale**) Copacul bătrân și focul mare: flash discret când sunt loviți. Rădăcina copacului rămâne afară până e distrusă de lup (se retrage singură doar când lupul pleacă, copacul e învins sau se termină ziua).
- [test] (1.01.2027, în joc; veverița prinsă de pe un client local la 1,7 m, calculul prinde până la 2,6 m; **NETESTAT: porc pe jumătate ascuns, întârziere reală de rețea, Relay**) Slash care nu lovea: veverița se prinde până la 3,8 m de ochi (PROVISIONAL), porcul pe care stă crucea contează și dacă e pe jumătate ascuns, serverul nu mai refuză slash-urile întârziate de rețea.
- [x] (1.01.2027, **testat în Editor, host + clienți locali; NETESTAT pe Relay, în build, cu mouse și tastatură reale**) Skill tree porci, partea 1: 3 puncte la start + 3 pe noapte, 9 skill-uri cu câte 3 niveluri (toate numerele PROVISIONAL). Pașii silențioși: după ce există sunet de pași. Verificat: cumpărare de pe client, cereri greșite refuzate de server, puncte după noapte, HP, regenerare, viteză de adunat, cost de reparație, HP la perete, resetare la restart. Neverificat: viteza de mers, stun-ul mai lung.
- [ ] Skill tree porci, partea 2: teleport prin fân, capcane, alarmă, lovitura cu ciocanul, scut. Skill tree lup: după ce testăm balansul.
- [ ] FPS, pasul următor: de găsit ce ține procesorul ocupat (profiler): ~2100 de desenări pe cadru, 1388 de obiecte separate; apoi măsurat într-un build la 1080p. (1.01.2027, măsurat în Editor, host singur, aceeași imagine, 1315x609: ~360 FPS. Marginea hărții ascunsă: 0%; 2 cascade de umbre în loc de 4: 0%; fără SSAO: ~3%; fără panoul de viață/buff-uri: ~6%. Făcut: panoul lucrează pe jumătate; câștigul nu l-am măsurat. Următorul pas: măsurat pe un PC slab, într-un build.)
- [x] (1.01.2027, **testat în Editor cu poze la 1920x1080, 1024x768, 2560x1080 și clicuri simulate; NETESTAT cu mouse real la hover, în build**) Meniu principal nou, „avizierul”: titlu, afiș WANTED cu lupul, poza porcilor, foi prinse în cuie ca butoane, fiecare cu o casă (PLAY paie, OPTIONS lemn, EXIT piatră). La hover pe EXIT se zidesc pietre de la stânga la dreapta; la click zidul se sparge, dispare și apare ARE YOU SURE?. Fișiere: `MainMenu`, `Resources/MenuPlanks, MenuProps, MenuPieces`.
- [x] (1.01.2027 seara, **testat în Editor cu poze și clicuri simulate, host singur; NETESTAT cu mouse real, cu clienți, în build**) Meniuri: bărbia lupului mai mare; cercul roșu din OPTIONS se desenează la click; HOST / cod / JOIN / BACK separate, codul are 6 locuri; barele negre (umbrele foilor vecine din imagine) scoase; HOW TO PLAY și meniul de pauză (Esc) în stilul avizierului, PAUSED sub ceas, anunțul DAY / NIGHT ascuns în pauză, ceasul ascuns în OPTIONS. Fișiere: `NetworkMenu.DrawPause`, `IntroPopup`, `MenuSheet`, `Resources/MenuPause, MenuHowTo`.
- [x] (1.01.2027 seara, **văzut în Editor pe host și pe un client local; NETESTAT la slash, pe Relay, în build**) Veverița are model (low-poly din cod, `SquirrelLook`), cu săritură și coadă care se mișcă. Coliziunea și prinderea sunt neschimbate.
- [x] (1.01.2027 noaptea, **testat în Editor, pe host și pe clienți locali; NETESTAT pe Relay și în build**) Toate piesele de build în stilul rustic (varianta B): podea, acoperiș, perete cu ușă, foc și scara varianta 2 (scânduri late, legate cu fân în X). Pereții simpli au rămas identici (comparați numeric cu cei vechi). Ghost-ul de la plasare are forma piesei, verde/roșu, și se schimbă cu materialul. Ușa casei de piatră e din lemn. Acoperișul e aproape plat (țigle până la ~0,22 m, coliziunea la 0,20 m). Coliziunile și regulile sunt neschimbate. Cod: `PieceLook` (partea comună), `WallLook`, `DoorWallLook`, `FloorLook`, `RoofLook`, `LadderLook`, `FirepitLook`. **Verificat:** aceleași găuri pe host și pe client la 30%, 70% și 95% stricăciuni (numeric), reparația readuce exact forma inițială, spart și prăbușit în lanț, flash la lovitură (pe host), flăcările, ușa se deschide pe host și pe client, urcat pe scară până pe acoperiș pe host (și cu scara stricată 95%), plasare reală prin server pentru podea, ușă, acoperiș, scară și foc, FPS cu 40 de piese: ~143 față de ~147 cu piesele vechi, 27 de piese distruse deodată: cel mai lung cadru 22 ms pe host. **Neverificat:** urcatul cu tasta W pe un client (acolo am verificat doar că zona scării există și drumul până pe acoperiș e liber), tonul de la blow, slash și blow reale de la lup, un jucător care intră mai târziu, FPS pe clienți.
- [x] (1.01.2027 seara, **testat în Editor pe host și pe un client local, cu poze și clicuri simulate; NETESTAT cu mouse real, pe Relay, în build**) Pauza: scânduri pe frânghii care cad de sus ca o scară de frânghie (varianta C); butoanele merg după ce au căzut toate (0,65 s). HOW TO PLAY: trei afișe cu desene (varianta C).
- [x] (1.01.2027, **testat în Editor cu poze la 1315x609, 1024x768, 2560x1080 și clicuri simulate, în meniul principal și peste joc, ca host singur; NETESTAT cu mouse real, în build, cu clienți**) OPTIONS în stilul avizierului: trei afișe (GRAPHICS cu case, GENERAL, CONTROLS) fără file. Lista de taste se derulează în foaie (rotiță sau mărul de pe sfoară), sfoara apare doar dacă lista nu încape. Fișiere: `OptionsMenu`, `MenuSheet` (comun cu `MainMenu`), `Resources/MenuOptions, MenuOptionBits`.
- [ ] Meniu: Pozele vechi `MenuBackground`, `MenuPigA`, `MenuPigB` nu mai sunt folosite, dar intră în build: de șters (cu acordul tău; porcii seamănă cu Peppa Pig).
- [ ] Skill tree pentru lup: 3 ramuri, cu mai puține opțiuni decât la porc (dorit de tine; conținutul și de unde vin punctele: nedecis).
- [x] (1.01.2027, **testat în Editor pe host**) Cooldown la blow 6 → 3 s (PROVIZORIU, pe Player.prefab): un ciclu întreg durează 7,4 s în loc de 10,4 s; focul cel mare se stinge în ~25 s în loc de ~34 s. Crește și damage-ul blow-ului la clădiri cu ~40% pe secundă: de urmărit la balans.
- [x] (1.01.2027, **testat în Editor pe host**) Insula de foc e cu 10% mai lată; copacii arși, portalul și focul s-au mutat odată cu ea, toate au podea sub ele.
- [x] (1.01.2027, **testat în Editor, host + 3 clienți locali; NETESTAT pe Relay și în build**) Marele foc refăcut: arde peste copaci căzuți, e de ~1,4 ori mai mare și are față (`FireFace`): rânjet amenințător când stă, furios și mai înalt după primul blow, speriat doar chiar înainte să se stingă. Mingile de foc pleacă din gură. Meniu: Piggy > Rebuild only the fire on the fire island (schimbă doar focul).
- [x] (1.01.2027, **testat în Editor, host + clienți locali**) Firepit cu lemne (PROVIZORIU): construit stins, cu lemne pentru 60 s; E îl aprinde sau pune 2 lemne (+45 s, maxim 135 s); blow-ul lupului îl stinge în 0,6 s, lemnele rămase nu se pierd, un perete îl apără.
- [x] (1.01.2027, **testat în Editor**) Termometru pentru porci în noaptea rece (`Thermometer`), în dreapta, deasupra listei de buffuri, nu se mută când o deschizi (loc pentru 4 buffuri; urcă doar dacă sunt mai multe). PROVIZORIU: 25 s până la fulg (începe damage-ul), încă 60 s până la craniu; damage-ul crește de la 0,25 la 3 HP/s; se reîncălzește în 12 s.
- [x] (1.01.2027, **verificat cu poze la 1920x1080, 1280x720, 1024x768 și în ferestre mici**: HUD, moarte, alegerea personajului, pauză, opțiuni, construcție, skill tree, cărți) Tot UI-ul se scalează cu rezoluția, după o singură regulă (`UiScale`). **Neverificat:** meniul principal, HOW TO PLAY, ecranul de final, rezoluții peste 1080p, build.
- [x] (1.01.2027, **prototip; testat în Editor, host + 3 clienți locali, cu lupul pe host și pe client; NETESTAT pe Relay și în build**) Insula de foc „THE GREAT FIRE": grămadă de lemne cu foc uriaș, portal propriu (ambele insule sunt deschise zilnic, în locuri diferite din cele 4; `islandsPerDay`). ~4 blow-uri complete sting focul, progresul rămâne toată ziua. Pașnic până la primul blow, apoi aruncă mingi de foc spre locul unde stă lupul (la 3-5 s, 10 damage, cerc de avertizare, minim 1 HP). Reguli în `GreatFire`, aspect în `IslandFire` / `Fireball`. Numerele sunt PROVIZORII, în Inspector. **Neverificat:** mingea de foc în zbor n-am văzut-o într-o poză (doar că lovește), sunete.
- [x] (1.01.2027, **testat în Editor**) Blow-ul se anulează dacă apeși o tastă de mișcare sau săritură (o apăsare NOUĂ, nu cea ținută din încărcare); cooldown-ul (acum 3 s) pornește de atunci. Pe ecran: „MOVE TO STOP BLOWING". **Neverificat:** cu tasta reală (am verificat funcția pe care o cheamă).
- [x] (1.01.2027, **testat în Editor cu frig accelerat**) Noaptea rece: doar dacă focul e stins COMPLET. Anunț pentru toți când se stinge, ninsoare, gheață pe ecran. Un porc la peste 5 m de un firepit APRINS se răcește (valorile sunt la termometru); mesaj la moarte „You froze to death!". PROVIZORIU.
- [x] (1.01.2027, **testat în Editor, construit de host și de client**) Tab nou OTHERS în meniul de construcție, cu FIREPIT (6 lemn + 6 piatră + 6 fân, 80 HP): pe pământ, pe fundație sau pe podeaua unui etaj; cade dacă dispare podeaua; lupul îl poate distruge.
- [x] (1.01.2027, **verificat cu poză prin ceață**) Portalul se vedea prin ceață: discul era transparent, acum e solid, acoperit de ceață și de obiecte ca orice alt obiect.
- [x] (1.01.2027, **verificat cu poze**) Efectele de ecran (vigneta de noapte, gheața, flash-ul roșu) acopereau bara de viață; acum stau în spatele HUD-ului (`ScreenOverlay`).
- [x] (1.01.2027, **prototip 1; testat în Editor, host + 3 clienți locali, cu lupul pe host și pe client; NETESTAT pe Relay și în build**) Insula lupului „THE OLD TREE": portal în pădure, în unul din 4 locuri alese de mână (`PortalSpots` în scenă, câte unul pe latură; se pot muta, adăuga, șterge), la întâmplare în fiecare zi; 200 de extrageri: 47/48/64/41, toate libere; un loc pus pe câmpie e ignorat; resursele și tufele îl ocolesc, cu căruță răsturnată, butoaie și semn; textul iese din semn ca duhul din lampă când te uiți la el. Insula e în scenă (`WolfIsland`), la 1600 m de câmpie. Copacul are 1000 HP/zi, fața și coroana se schimbă progresiv. Copacul e pașnic până primește prima lovitură; atunci se uită urât (ochi roșii, sprâncene coborâte, tremură) și abia apoi ies rădăcinile (după ~1 s); se calmează dacă lupul pleacă de pe insulă. Ochii urmăresc lupul mereu (`IslandTree.SetMood`, `treeAngry` sincronizat). 3 rădăcini: avertizează, lovesc cu 10, mor dintr-un hit, revin în 7 s, nu pot omorî lupul (minim 1 HP). Bonus: până la +50% damage la LEMN noaptea următoare (slash și blow), proporțional cu cât a fost rănit copacul. La noapte lupul e scos în pădure; cine cade de pe insulă revine pe ea. Dev mode: buton WOLF TO PORTAL. Toate numerele sunt PROVIZORII, în Inspector pe `IslandSystem`. **Neverificat:** animația semnului în mișcare (văzut doar deschis complet), bonusul pe un perete real (verificat doar calculul), cum se simt rădăcinile în joc.
- [x] (1.01.2027, **testat în Editor**) Porcul cu laba lupului în mână: apărea când același corp era întâi lup, apoi porc (doar în teste, serverul nu permite a doua alegere). `Hotbar.Configure` ascunde acum laba la schimbarea rolului.
- [x] (1.01.2027, **testat în Editor pe host**) Marginea hărții: lupul era oprit la 70 m, dar obiectele stăteau la 72-75 m. Acum gardurile, pietrele și copacii stau pe linia unde ești oprit, golurile sunt umplute (102 piese noi, `*_edgefill`), peretele invizibil e pe aceeași linie. Din 101 locuri testate, în 90 obiectul e la sub 0,8 m, în restul la cel mult 2,1 m. Unealtă: Piggy > Tighten the edge of the map (păstrează ce ai mutat tu).
- [x] (1.01.2027, **testat în Editor: 37.000 de verificări cu lupul împingându-le spre margine, 0 ieșiri**) Veverițele rămân doar unde ajunge lupul: nu mai pot ieși din zonă când ocolesc un obstacol și evită spațiile prea înguste pentru lup.
- [x] (1.01.2027, **testat în Editor, host + 3 clienți locali, intrarea în portal făcută prin teleport de test; NETESTAT pe Relay, în build și mergând cu tastatura; panoul semnului nevăzut pe ecran cu textul nou**) O singură insulă pe zi: ambele portaluri sunt deschise dimineața, iar când lupul intră într-unul, celălalt își trage carul, butoaiele și semnul înăuntru și se strânge până dispare. Semnul spune ONE PER DAY. Cât e lovit copacul bătrân, toți copacii din pădure se închid spre maro; dimineața sunt iar verzi (revenirea la verde neverificată în poză).
- [x] (1.01.2027, **testat în Editor, host + 3 clienți locali, cu clickuri simulate; NETESTAT pe Relay, în build, cu mouse real; ridicarea pozei sub mouse nevăzută**) Ecranul "Choose your character" e o carte de povești (`Resources/MenuChoose.png`): lupul pe o pagină, trei porci fără nume pe cealaltă, pentru că în joc sunt identici; cei ocupați sunt întunecați, cu TAKEN.
- [x] (1.01.2027, **testat în Editor, doar pe host, cu lupul și cu porcul, mers automat; NETESTAT pe clienți, pe Relay, în build și cu tastatura**) Intrarea în vizuina lupului: lupul intră și iese în picioare (pe interior încăpeau 2,85 m din cauza coliderului invizibil al stâncii de sus, acum 4,1 m; lupul are 3,4 m), tunel închis în laterale, sus și în spate. Refacere: meniul `Piggy > Rebuild only the cave mouth`.
- [x] Porcii rămân identici în joc și în cartea de alegere (hotărât 1.01.2027); replica lor: "Talk to the door."
- [x] (2.01.2027, **testat prin script în Editor, host + 3 clienți locali; NETESTAT cu mouse și tastatură reale, pe Relay, în build**) Cazanul, pasul 1 (forme simple): două fântâni, găleată (E ținut 5 s), cazan din OTHERS, 2 găleți + 45 s de foc, opărire 50 HP. Verificat: tot lanțul făcut de un porc client; al doilea cazan refuzat; suflatul oprește fierberea și progresul rămâne; lovește la 3 m, nu lovește la 8 m, în lateral sau prin perete; slash-ul varsă găleata; lupul are 150 HP și 3 opăriri îl omoară („The wolf was boiled."). Neverificat: stun-ul de 1 s, spargerea cazanului de către lup, cazanul pus pe podea în casă, stropii văzuți, viteza cu găleata.
- [x] (2.01.2027, doar valoarea verificată, NETESTAT în joc) Cooldown la piatră: 3 s (era 5 s).
- [ ] **Pasul 2: playtest cu cazanul. E fun? Echilibrare (HP lup, damage, timp de fiert, distanța fântânilor).**
- [ ] Cazan, pasul 3, doar dacă e fun: aspect, sunete, animații, poză proprie în meniul de build, HOW TO PLAY.
- [ ] **ÎN LUCRU, pauză pe 2.01.2027: porcul doborât, cărat în vizuină, mâncat** (`PigDown.cs`, `WolfCarry.cs`; numere provizorii). Codul e scris și compilează, testul e doar început.
  - Verificat prin script (Editor, host + 3 clienți locali): la 0 HP de la lup porcul cade (nu moare), prietenul îl ridică ținând E 5 s (30 HP), lupul îl ia în spate ținând E.
  - De testat: cum arată pe ecran (corp, cameră, texte); pus jos; viteza de 80%, fără slash / blow; drumul prin gura peșterii; mâncatul în vizuină (5 s, doar foame); piatra tare și apa clocotită îl eliberează; ridicat singur la 60 s; a doua cădere = moarte fără prieten; dimineața îl eliberează; finalul meciului; foamea și frigul omoară direct; mouse și tastatură reale, Relay, build.
  - După teste: de scris mecanica în `GAME_DESIGN.md`.
- [ ] Apoi: agățatul de copaci când ești cărat (inel care se strânge, click la timp: perfect = lupul ținut 1,5 s și 2 puncte, bun = 0,7 s și 1 punct, ratat = 3 s pauză; 3 puncte = liber cu 30 HP, lupul amețit 2 s; merge pe orice e solid). Întâi se măsoară drumurile spre peșteră.
- [ ] Insule, mai departe: alte insule, sunete (rădăcini, portal, foc), echilibrare după test.
- [x] (1.01.2027 seara) Build nou cu meniul și OPTIONS noi și pereții noi: 152 MB, 0 erori, 3 avertismente; pornit 14 s într-o fereastră, fără erori în log (ecranul nu l-am văzut). Arhiva: `Builds/ComeHereLittlePiggy_2027-01-01.zip` (62 MB).
- [ ] **(1.01.2027, BUILD NOU de testat, 139 MB, 0 erori; NIMIC din lista asta nu a fost văzut în joc de mine)** Lup + porc pe Relay, cu dev mode (`=`) și PIG AUTO-RUN: **(1)** slash pe porc care aleargă și pe veveriță: marcaj instant la hit, bară de cooldown sub cruce; **(2)** lupul lovit cu piatră devine alb (confirmat de tine); **(3)** porcul lovit: flash roșu pe margini și shake; **(4)** noaptea ca porc: ceață liniară (curat până la ~7 m, pierdut la ~17 m) și vignetă 0,45; **(5)** aruncarea: pleacă pe cruce, încărcarea dă distanța, fără previzualizare; **(6)** stamina: sprint ×1,5 ~5 s, bară deasupra hotbar-ului; **(7)** Options > General: rezoluția ca listă derulantă, schimbarea ferestrei în build, FULLSCREEN / WINDOWED; **(8)** blana din peșteră merge în slotul 4 și o pui tu cu 4; **(9)** moartea lupului, PLAY AGAIN, apoi mesajul „A NEW MATCH IS STARTING" și alegerea personajelor; **(10)** Y: skill tree-ul; hover: textele nu își schimbă culoarea; **(11)** audio: urlet, pădure, bătăi de inimă din noile foldere. Rezultatele le notezi aici.
- [ ] **(1.01.2027, noapte: BUILD DE DEV de testat, `Builds/DevTest/Dev Test.exe`, 166 MB, 0 erori, 3 avertismente; pornit 15 s fără erori în log, ecranul nevăzut; zip-ul vechi neatins)** Buton nou în dev mode pe ecranul lupului: AUTO-SLASH (verificat în Editor cu lupul pe client). De testat pe Relay: **(1)** meniul de build cu mouse real, toate cele 4 scânduri; **(2)** capcana: lupul o vede doar de aproape, cușca se ridică, 10 damage, ținut 1,5 s; **(3)** teleport F, întrerupt de slash; **(4)** scut click dreapta, parry și ținut; **(5)** skill tree, deblocare cu 1 punct; **(6)** ziua de 3 min și strângerea de 2x mai rapidă; **(7)** ușa și frânghia pauzei.
**Decis în chat:**
- [x] (2.01.2027, **testat în Editor, host + 3 clienți locali, 2 restarturi la rând, restart cerut prin script; NETESTAT pe Relay, în build și cu butonul apăsat de mână**) PLAY AGAIN reface harta de la 0: structurile, merele căzute și veverițele erau create fără „dispari cu scena", deci supraviețuiau (`Spawn(true)` în `BuildSystem`, `AppleTrees`, `SquirrelManager`). La fiecare restart rămânea și un NetworkManager în plus; acum copia se șterge (`RestartNotice.OnSceneLoaded`). Verificat: 67 de piese -> 0 pe toate ecranele, 1 NetworkManager, meciul nou pornește.
- [x] (2.01.2027, **testat prin script în Editor, pe host, casă de 3 etaje 3x3; clienții văd aceleași piese; NETESTAT: plasare cu mouse-ul, plasare cerută de un client, build, Relay**) Building, 3 reparații: **(1)** roof-ul cu snapping ține cont de înălțimea la care te uiți, sare peste locurile ocupate și se pune pe partea ta de perete; **(2)** podeaua de la etaj ține pereți interiori (cad dacă dispare podeaua); **(3)** un roof se poate sprijini pe roof-ul vecin care stă pe un perete. Efect secundar: când cade un perete de jos, podeaua de deasupra rămâne dacă o ține roof-ul vecin; pereții de sus cad ca înainte.
- [x] (2.01.2027, **testat prin script în Editor, host + clienți locali; NETESTAT cu mouse și tastatură reale, în build, pe Relay**) Feedback playtest, lucruri mici: veverița dă 5 HP; florile de heal 65% câmpie (din 300: 208 câmpie, 92 pădure) și cresc la 25-50 s (PROVISIONAL, era 40-80); text „Walk, sprint and crouch"; hitbox flăcări -10% (numai valoarea schimbată, netestat în joc); scara prinde doar de aproape și doar dacă te uiți spre ea; click dreapta cu piatra = zoom, scutul cere mâna goală; lumina de la campfire nu mai trece prin pereți (umbre; de departe scade după cât e închisă casa); UI: SHIELD și TELEPORT la stânga sloturilor, textele de build mai sus, „ready in" deasupra țintei.
- [x] (2.01.2027, **testat prin script, lupul pe un client local; NETESTAT cu mouse real, în build, pe Relay**) GIVE UP nu mai consumă: contorul crește doar când lupul ALEGE un card. Cauza: creștea când prindea veverița. Verificat: 4 GIVE UP la rând = 0/3; după 3 alese nu mai apar carduri; ziua nouă = 0/3; două veverițe odată: GIVE UP la prima, a doua apare separat. Butonul dev PERK CARDS nu se pune la cele 3. Panoul BUFFS arată „chosen today: x / 3".
- [x] (2.01.2027, verificat la o recompilare) `Tools/dev/quiet-unity.ps1`: ferestrele de load ale clonelor Unity merg pe monitorul secundar.
- [ ] Feedback playtest 2.01.2027, rămas: torță (de discutat); balans lup și „nu e fun" (de discutat, studii de caz); consum Relay.
- [x] (31.12.2026, **cod făcut, testat local pe host + 3 clienți Multiplayer Play Mode; NETESTAT pe Relay**) Restart: jucătorii vechi se despawnează ÎNAINTE de reîncărcarea scenei (cauza: ei rămâneau „cu personaj ales" cât timp lobby-ul nou era deja activ, deci meciul pornea imediat și timerul curgea), fiecare jucător nou apare când SCENA LUI s-a încărcat (un client lent nu îi mai ține pe ceilalți), cursorul e liber în lobby și pentru cine nu a ales încă. Verificat: după restart started=False, toți 4 „unchosen", cu 3 din 4 care aleg meciul NU pornește, la al 4-lea pornește; pe clienți cursor liber. Neverificat: Relay real, mouse real pe client, cazul cu un client care se încarcă lent. Mesaj de final: lupul ucis cu pietre acum scrie „The wolf was stoned to death." (înainte „The wolf starved." fix), iar lupul ucis cu pietre vede „You were stoned to death!" (înainte „The wolf ate you!"); verificat doar cauza replicată (Stones), nu textul pe ecran.
- [x] (1.01.2027, **după testul tău pe Relay; compilat 0 erori, netestat din nou**) Restart, 2 probleme găsite de tine: **(a)** textul mesajului din lobby ieșea din casetă, acum e pe rânduri separate într-o casetă mai mare; **(b)** clientul aștepta ~10 s fără să știe ce se întâmplă: acum vede un ecran „THE HOST IS RESTARTING THE MATCH / Loading the new match, please wait...” din momentul în care începe reîncărcarea scenei (`SceneEvent Load`) până apare noul lui jucător (plasă de siguranță 40 s). Tot în `RestartNotice`.
- [x] (1.01.2027, **compilat, 0 erori; NETESTAT în joc**) Mesaj în lobby: când un meci care mergea pentru tine se termină și ajungi iar la alegerea personajului apare 9 s „A NEW MATCH IS STARTING. Choose your character again.” (`RestartNotice`, pe obiectul NetworkManager, care supraviețuiește reîncărcării scenei; adăugat din `MatchState.OnNetworkSpawn`). Dispare când alegi. Rămas din rândul vechi: verificarea restartului pe Relay real și de aflat dacă revenirea după ~20 s mai apare. Vechi: de aflat dacă revenirea după ~20 s mai apare (nu a mai apărut în testul local). Reîncărcare curată pentru toți (varianta C), indiferent dacă restartul vine din ecranul de final sau din Esc. Meciul și timpul zilei pornesc abia după ce toți 4 au ales; cine a ales rămâne înghețat. Cursorul se deblochează la intrarea în lobby. Mesaj vizibil dacă ești mutat înapoi. De găsit și cauza blocării (revenire în lobby după ~20 s).
- [x] (31.12.2026, **cod făcut, testat prin scripturi pe host, 4 jucători locali; NETESTAT cu latență reală / Relay / mouse real**) Slash cu detecție pe client: ecranul lupului trimite ce porci și ce veveriță au atins ghearele (`ClientDetect`), serverul acceptă dacă ținta e vie, are personaj ales și e la cel mult `maxAttackRange + lagForgiveness` (3,2 + 2 m, configurabil) de lup; testul propriu al serverului rămâne și el valabil (se adună). **Verificat:** porc la 4,9 m: fără claim 100 → 100 (ratează), cu claim 100 → 75; claim de la 12 m refuzat (75 → 75); `ClientDetect` găsește porcul la ~2,7 m. **Neverificat:** veverițele (același cod, netestat), cu ping real (nu există test care să simuleze latența), claim-ul nu verifică pereții (un client modificat ar putea lovi prin perete în 5,2 m), nu am pus încă feedback instant de hit pe ecranul lupului (vine tot de la server).
- [x] (31.12.2026, **cod făcut, testat pe host (1 jucător), Editor; NETESTAT cu mouse real și pe clienți**) Stone throw: (1) previzualizare a traiectoriei în timpul încărcării (puncte aurii + o bilă unde aterizează), desenată cu aceeași țintire și aceeași viteză ca aruncarea reală (`Hotbar.ShowThrowPreview`); (2) raza de țintire ignoră acum corpul porcului și resursele mici (`Hotbar.SolidRay`), înainte un pebble sau o creangă de sub cruce devenea „ținta". **Cauza „random" găsită (verificat numeric):** piatra aterizează aproape de cruce (0,1–0,7 m) la orice încărcare, DAR unghiul de lansare depinde mult de încărcare: la 18 m, încărcare 5% → 24°, încărcare 100% → 3°. Același punct, traiectorii foarte diferite (lob înalt vs plat), deci „merge ba mai sus ba mai jos". Dacă ținta e prea departe pentru viteza aleasă, piatra pleacă drept și cade în față. **De decis cu tine:** vrei traiectorie mereu plată (încărcarea doar crește distanța) sau o lăsăm cu lob? Neverificat: cum se simte cu mouse-ul, previzualizarea pe ecran real (am văzut doar skill tree-ul în screenshot).
- [x] (1.01.2027, **după testul tău: flash pe lup MERGE; compilat 0 erori, schimbările de mai jos netestate**) Respirația sintetică a lupului a fost ȘTEARSĂ (era „groaznică, sparge urechile"); rămâne ideea cu o înregistrare făcută de tine. Ceața porcului noaptea: din ExponentialSquared în Linear, curat până la `pigNightFogStart` (7 m), pierdut în întuneric de la `pigNightFogEnd` (17 m), ca zona din jurul porcului să fie mai luminoasă și depărtarea să rămână la fel; vigneta 0,55 → 0,45. Valorile sunt în Inspector pe DayNightCycle (PROVISIONAL).
- [x] (1.01.2027, înlocuit de lista de test de jos) build vechi cu respirația și ceața exponențială.
- [x] (1.01.2027, **verificat în Editor, host + clienți locali; netestat în build / cu mouse real**) Dev mode pe `=` sau `+`, ascuns (nu e în controale): coloană separată de butoane (LAST 20 s, PERK CARDS, WOLF -50 HP, PIGS -25 HP, STUN WOLF, KILL WOLF, PIG AUTO-RUN). Creative (L) rămâne pentru toți, doar cu resurse infinite și SKIP DAY / SKIP NIGHT. Serverul execută comenzile dev doar pentru un jucător cu dev mode pornit (`Inventory.Dev`). **Verificat:** fără dev mode comanda WOLF -50 nu face nimic (100 → 100), cu dev mode lupul scade 100 → 50; PIG AUTO-RUN mută porcul în cerc (~8 m rază) cu stamina rămasă plină. **Neverificat:** butoanele PIGS -25 HP, KILL WOLF, PERK CARDS, LAST 20 s; cum arată panoul pe ecran; tasta `=` reală. Atenție: orice jucător care apasă `=` are dev mode (nu există blocare), deci nu apare în controale, dar nu e secret criptografic.
- [x] (1.01.2027, **compilat, 0 erori; „merge ok" după testul tău manual în Editor; NEVERIFICAT de mine cu numere, pe clienți sau pe Relay**) Stamină la sprint pentru porci (varianta B, PROVISIONAL): sprint ×1,5 (lupul are ×1,25) cât ține bara (5 s), refacere 10 s care începe la 1 s după ultimul sprint, bloc de 2 s dacă bara se golește; bară subțire deasupra hotbar-ului, apare doar când nu e plină (roșie la blocare). Toate valorile în Inspector pe `FirstPersonController` (`staminaSprintSpeed`, `sprintStaminaSeconds`, `sprintRegenSeconds`, `sprintRegenDelay`, `sprintEmptyLockSeconds`). Starea e locală pe clientul porcului, ca restul mișcării lui (mișcarea e autoritară pe client). De testat: dacă ×1,5 face fuga prea ușoară sau prea grea față de lup.
- [x] (1.01.2027, **redesign la cererea ta; compilat 0 erori; NEVERIFICAT pe ecran (nici Editor, nici build)**) Rezoluția nu mai are săgeți stânga-dreapta: e o bară cu o săgeată în jos, lista de rezoluții se deschide dedesubt (cea mai mare sus, derulabilă), iar fereastra se schimbă abia când alegi una; click în altă parte închide lista; cât e deschisă, restul meniului nu reacționează. FULLSCREEN / WINDOWED rămân butoane.
- [x] (1.01.2027, vechi, înlocuit de rândul de mai sus) Rezoluție: Options > General are acum rezoluție (`<` `>` peste mărimile monitorului) și FULLSCREEN / WINDOWED, salvate în PlayerPrefs (`GameSettings.SetDisplay`), aplicate la pornire. În Editor se salvează doar alegerea (Game view nu e fereastră reală). Neverificat: că fereastra chiar se schimbă în build; butonul ales se deosebește slab de celălalt.
- [x] (1.01.2027, **compilat, 0 erori; netestat în joc**) Stone throw: previzualizarea traiectoriei (linia galbenă și bila de aterizare) a fost ELIMINATĂ la cererea ta (prea ușor pentru jucători). Țintirea și încărcarea rămân ca mai jos; cercetarea din „Stone throw: de îmbunătățit" cu traiectorie vizibilă nu se mai aplică.
- [x] (1.01.2027, **cod făcut, verificat numeric pe host (Editor); NEVERIFICAT cu mouse real / Relay**) Stone throw, după feedbackul tău („crucea pare degeaba", boltă când te uiți drept): piatra pleacă pe direcția crucii, iar țintirea automată o ridică doar cât trebuie pentru gravitație, maxim `throwLiftWeakDegrees` (4°) la încărcare slabă și `throwLiftFullDegrees` (30°) la încărcare maximă (PROVISIONAL, în Inspector pe `FirstPersonController`). O țintă care cere mai mult lift nu mai e aruncată în boltă: piatra cade mai aproape, deci încărcarea decide distanța. **Verificat:** țintă la 45 m: încărcare maximă aterizează la 44,2 m (unghi 19,8°), încărcările mici pleacă pe cruce și cad la 7–10 m; țintă la 18 m: de la încărcare 60% aterizează pe ea, sub 30% cade la ~6 m. Previzualizarea nu mai desenează primii 3 m din fața camerei (nu mai arată ca un „spike") și e mai subțire. **Neverificat:** cum se simte cu mouse-ul, previzualizarea pe ecran după schimbare; valorile 4° / 30° sunt de ajustat după test.
- [x] (31.12.2026, **doar aspect, placeholder; verificat pe host cu screenshot, fără mouse real**) Skill tree: Y deschide ecranul (mouse liber, porcul stă pe loc, Esc/Y îl închid), 3 panouri Hay/Wood/Stone cu 2x4 slot-uri legate prin linii, „+" gri în dreapta jos la fiecare, hover cu text. Nu există puncte și nicio abilitate nu face nimic încă. Numele slot-urilor sunt PROVISIONAL (primul din fiecare = viteza de colectare a resursei, cum ai cerut). Idei de discutat (pro/contra): rucsac cu limită de transport ca skill, HP + regen la Stone, speed/stealth la Hay. **Neverificat:** hover cu mouse real, comportamentul cu Esc, pe clienți.
- [x] (31.12.2026, **doar cod, compilat, 0 erori; hover NEVERIFICAT cu mouse real**) Texte IMGUI: culoarea nu se mai schimbă la hover. La toate atribuirile `normal.textColor` din 10 fișiere (`BuffsPanel`, `BushField`, `DayNightCycle`, `IntroPopup`, `OptionsMenu`, `PigPerks`, `PlayerCharacter`, `ResourceGatherer`, `WolfAttackDebug`, `SkillTreeUI`) am pus `hover` și `active` egale cu `normal`. Regulă nouă în CLAUDE.md. Textele care nu setează deloc culoarea (stil implicit) nu au fost atinse.
- [x] (1.01.2027, înlocuit de lista de test de jos) build intermediar.
- [x] (1.01.2027, **compilat, 0 erori; NETESTAT în joc, nici pe Relay**) Slash, feedback: hit marker INSTANT (crucea se umflă și se înroșește, hit-stop și shake în momentul click-ului, când ecranul lupului vede ghearele atingând o țintă, `WolfAttack.PredictHit` via `ShowHitFeedback`; serverul mai aduce doar slow-ul, iar dacă a lovit ceva ce clientul nu a văzut, feedback-ul vine atunci) și o bară subțire de cooldown sub cruce (`SlashCooldown01`, desenată în `ResourceGatherer`). Rămas din rândul vechi: Detecție pe client, validată de server cu toleranță (varianta B). Feedback clar de hit și de cooldown. De verificat și cazurile când nu lovește veverițe sau porci nici când stau pe loc.
- [ ] Puncte: 1 punct per veveriță; la porci 3 puncte per noapte supraviețuită (PROVISIONAL, de testat; 5 a fost ideea inițială). Punctele nu expiră. Popup „ai primit X puncte, apasă Y" cu fade out; Y deschide panoul de augmentări (inclusiv GIVE UP). Cardurile rămân random. Cardurile nu se mai deschid automat (jucătorii le apasă fără să citească).
- [x] (făcut 1.01.2027, vezi rândul „Stamină" mai sus) Stamină la sprint pentru porci, varianta B: ~5 s de sprint, refacere ~10 s (începe după ~1 s fără sprint), pauză ~2 s dacă bara se golește complet (PROVISIONAL, de ajustat). Înainte de a o fixa, verific viteza lupului față de porcul care sprintează.
- [ ] Locuri sigure: nu trebuie să existe un loc în care un porc poate sta la nesfârșit fără să fie ajuns de lup. Dacă există ascunzători, au limită (lupul le sparge sau porcul e scos după un timp). Obstacole prin care lupul nu poate trece sunt ok, dar fără locuri sigure.
- [x] (făcut 1.01.2027, vezi rândul „Rezoluția nu mai are săgeți") Rezoluție: Options > General, listă de rezoluții + fullscreen / windowed, salvate în PlayerPrefs.
- [x] (rezolvat 1.01.2027, vezi rândurile „Stone throw" mai sus) Stone throw: aruncarea e inconsecventă (piatra încărcată merge uneori mai sus sau în altă parte decât crucea). Cauză probabilă (neconfirmată): `Hotbar.AimDirection` țintește punctul lovit de o rază de la cameră (frunze, tufișuri, ținte la >60 m → fără rază, piatra pleacă drept). De făcut: țintire consecventă + traiectorie/punct de aterizare + aruncarea apare imediat la jucătorul care o aruncă (acum așteaptă serverul). Vezi cercetarea de mai sus.

**De gândit / de decis:**
- [ ] Ziua de 5 min e prea lungă pentru lup (se plictisește în pădure). Direcția aleasă: lupul primește lucruri de făcut ziua; durata se poate scurta (~3 min) dacă nu găsim ceva bun. Casele mai rezistente: abia după ce rezolvăm balansul.
- [ ] **(1.01.2027, DECIS în chat, prototip în lucru: vezi GAME_DESIGN „floating islands")** Zone ale lupului în pădure, varianta veche: pool de zone, 2–3 apar random pe zi în locuri diferite; fiecare zonă are un efect fix pentru noapte; lupul alege dacă merge sau nu. Exemple: zona copacilor (distruge ~10 copaci → mai mult damage contra lemn), zona focului (suflă focul de câteva ori → noaptea e frig; casele de piatră au nevoie de un foc înăuntru, altfel porcii iau damage în timp). Porcii văd ce efect e activ. Focul din casă e o mecanică nouă (combustibil, durată): de decis separat.
- [ ] Merele de aur se înlocuiesc / se schimbă: playerii nu le găsesc și nu le recunosc. Direcție: perk temporar (doar noaptea/ziua respectivă, ca la lup), maxim unul pe zi (concurență între porci), obiect ușor de găsit (fascicul de lumină sau iconiță). Posibil buff mic permanent. Codul din pom rămâne dezactivat, nu șters. Interfața cu carduri (`PigPerks`) se poate refolosi.
- [ ] Skill tree pentru porci în stil WoW Classic: ~3 ramuri (idee: Constructor, Culegător, Supraviețuitor), trepte care se deschid după N puncte puse în ramură, talent puternic la capăt, reset la fiecare meci. Cardurile de la mere nu fac parte din el. Detaliile le dă utilizatorul. Un meci ține 3–5 zile (spus de utilizator, 1.01.2027), deci arborele se dimensionează pentru asta.

</details>

<details open>
<summary><b>Pig Skill Tree: Hay Mastery / teleport (discutat 31.12.2026, prima versiune făcută 1.01.2027; tot ce e mai jos e PROVISIONAL până la test)</b></summary>

**Lot nou 1.01.2027 (testat: Editor, host + 3 clone locale; NEtestat: Relay, build, sunete, taste reale; numerele sunt PROVIZORII):**
- [x] Ziua 3 min (test), merele se coc proporțional (108 s). Cules la jumătate (0,5 s / 3,5 s), târnăcop +20%.
- [x] Creative = puncte nelimitate în skill tree; un punct ajunge ca să deblochezi următorul.
- [x] Teleport prin fân. **Verificat:** pe host și pe client, max 4 grămezi, întrerupt de damage → stun, fără cooldown.
- [x] Capcană de lemn. **Verificat:** 10 damage, ține lupul 1,5 s, dispare, vizibilă abia de aproape, o zgârietură o strică, max 2. Blow pe capcană: nevăzut în test.
- [x] Capcana D, cușcă din bețe (aleasă de tine): plată cu frunze, bețele se ridică în jurul lupului. **Verificat:** Editor, pe host, cu poze (închiderea forțată din test, nu călcată de lup). NEtestat: pe clienți, ce vede lupul, Relay, build.
- [x] Scut cu parry. **Verificat cu lup și porc pe clienți:** parry = 0 damage și lup amețit 1 s; ținut = 13 din 25 damage. Blow prin scut: nevăzut în test.
- [x] (1.01.2027, **verificat în Editor, host + 3 clienți locali, cu comenzi de test, nu cu mouse/tastatură reale; NETESTAT pe Relay și în build**) Lotul de după test: te ascunzi în căpițe cu E (urechile se văd, un porc pe căpiță, slash și suflu te scot afară); teleport doar din căpiță în altă căpiță liberă a ta, ajungi tot ascuns, cooldown 22,5 s; căpițe de 1,5x; parry cooldown 5 s; scut triunghiular de piatră în mâna dreaptă; fâșiile de fân de deasupra ușii nu se mai suprapun cu grinda; sunetul de teleport -35% (neascultat).
- [x] (1.01.2027, **verificat în Editor pe host cu poză; NETESTAT pe Relay**) Urechile din căpiță ies dintr-o latură, înclinate, una sub alta, de 1,6x; partea e alta la fiecare căpiță. Build de dev refăcut după: `Builds/DevTest/Dev Test.exe` (0 erori, 3 avertismente, pornit 15 s fără excepții, ecranul nevăzut).
- [x] (2.01.2027, **verificat în Editor pe host, cu poze din 4 momente; NEVĂZUT în mișcare, pe clienți, în build și pe Relay; click-ul de sărit netestat**) Lobby: cartea închisă (THE THREE LITTLE PIGS, choose your character) stă pe mijloc până apeși pe ea, coperta se întoarce în 1,2 s, apoi alegi personajul; click în timpul deschiderii sare animația (`BookOpening.cs`).
- [x] (2.01.2027) Pe coperta cărții scrie „click to / choose your character”. Hierarchy grupată (Camera and Light, World cu Cart Corner, Wolf Islands, Menu and Debug; obiectele de rețea rămân sus). Skill points: 0 în prima zi, +3 după fiecare noapte (**verificat în Editor, host + clienți**). Build de dev refăcut (`Builds/DevTest/Dev Test.exe`, ecranul nevăzut, Relay netestat).
- [ ] De decis: scutul apără din toate direcțiile sau doar din față?
- [x] Meniul de build, modelul A (2 frânghii cu 4 scânduri + foaie cu piese). **Verificat:** Editor, host, poze pe HAY și WOOD și un click simulat pe Wall. NEtestat: STONE și OTHER pe ecran, mouse real, clienți, alte rezoluții, build.
- [x] Ușa fără proptele în colțuri și frânghia pauzei până sus. **Verificat:** Editor, host, cu poze (ușa de lemn).
- [x] Lista de sunete din joc, dată în chat.
**Structură:** 3 mastery (Hay: Mobility/Stealth, Wood: Construction/Traps, Stone: Combat/Defense), fiecare cu 2 sub-ramuri de 2–3 skill-uri, fără prerequisite complexe. Bonusuri pasive incluse. Meci normal = 3 nopți ≈ 9 puncte (3 pe noapte). Cost: pasive 1, active ~3, plus trepte care se deschid după N puncte puse în ramură (A + C combinate, de testat). Porcul nu trebuie să poată lua jumătate din arbore.
- [x] (făcut, vezi lotul de mai sus) **Hay teleport (între propriile grămezi):** F pornește modul de țintire, cerc de ~20 m cu grămezile proprii din range (iconiță F), crosshair pe grămadă + F ca să selectezi. Wind-up 0,75 s (de testat), sunet doar la origine (ca Omen în Valorant). Orice damage primit în wind-up întrerupe teleportul și dă stun; teleportul anulat nu are cooldown. Mișcarea redusă în wind-up (viteza lupului la încărcarea blow-ului, ~10%, de verificat); selecția rămâne cât vrea porcul; mișcarea poate anula selecția doar dacă porcul nu se poate mișca deloc în mod. Teleportul are cooldown, nu e one-way. Latența Relay: serverul acceptă întreruperea cu toleranță mică (~0,1 s).
- [x] (făcut) **Grămezi de fân:** doar ale tale; vizibile lupului, dar lupul nu vede cine le deține; nu în case; cooldown la construit; max ~6 (idk, de testat); HP puțin mai mare (un blow distruge mai multe obiecte deodată, tufe + grămezi).
- [ ] **Aspect (referință Deadlock, Slowing Hex):** când modul de teleport e pornit, ecranul se întunecă puțin în jur, țintele disponibile din range au iconiță cu tasta de apăsat, cercul de range e vizibil pe jos. Doar ce e utilizabil rămâne luminos; tot restul, inclusiv grămezile din afara range-ului, se întunecă odată cu fundalul.
- [ ] Alte skill-uri (idei acceptate momentan): Hay: pași mai silențioși, grămadă momeală; Wood: reparații mai rapide sau +HP, capcană care încetinește lupul, alarmă (limită de capcane active); Stone: upgrade-uri de aruncare, lovitură melee cu ciocanul, armură sau scut cu parry (fereastră generoasă sau decisă pe client din cauza latenței).
- [ ] **De decis:** cât de mare e câmpia față de cercul de 20 m (de măsurat), cooldown-ul teleportului, costul grămezilor, efectul parry-ului (lupul e deja încetinit după un hit).

</details>

<details open>
<summary><b>Rămase de mai înainte (puncte deschise păstrate)</b></summary>

- [ ] [DE LĂMURIT] Teleportare mică (stânga/dreapta/spate) la mers într-o zonă, poziție raportată (-0,143; 0,808; 0,045). Nu am reprodus: un porc traversează centrul fără deviere (0,000 m); lupul are un pas lateral de 0,36 m la x=8,7. Marginea hărții o aranjezi tu, eu verific teleportarea.
- [ ] [DISCUȚIE, maybe] Reluăm ideea ca fiecare animal să dea un buff anume: iepure = jump boost sau sprint, veveriță = damage contra lemn; pentru piatră de stabilit.
- [ ] [DISCUȚIE, nu acum] Construcția să nu fie instantanee (de ex. 3 s): lupul sparge un obiect, vrea să intre, iar porcul pune peretele la loc imediat.
- [ ] Opțiune de REPLACE: ți-ai făcut baza din fân repede și vrei să urci la lemn sau piatră (înlocuiești piesa, nu o demolezi și refaci).
- [ ] Capcane: în tab-ul de Hay un „cover up", ca să acoperi capcanele (se leagă de capcanele / sabotajul între porci, încă nehotărâte în GAME_DESIGN).
- [ ] Niciun text peste care dai hover nu își mai ia highlight. [?] Toate textele din joc (etichete, cronometru, HUD)? Timerul e deja reparat; verific restul.
- [ ] [DISCUȚIE] Sistem de healing pentru ambele tabere. Idee: porcii pot mânca flori rare. Pentru lup, de stabilit.
- [ ] [DISCUȚIE] Ciuperci care dau night vision, și noaptea mai greu de văzut pentru porci.
- [x] BIGGER ROCK fără cooldown dublu (rămâne 5 s; piatra mai mare și +2 s stun rămân) și FASTER GATHERING = +10% viteză reală (timp ÷ 1,10), vitezele se înmulțesc (PROVISIONAL). **Verificat numeric pe host:** buștean 7,00 → 6,36 s (×1,100 viteză), cu măr 5,73 s (×1,222), piatră 10,50 → 9,55 s (×1,100), cooldown 5 → 5. **Neverificat:** cu târnăcopul, în joc cu mâna și mouse-ul. Atenție: mărul rămâne codat ca timp ×0,9 (adică +11,1% viteză), nu exact +10%. GAME_DESIGN.md actualizat.
- [x] Toate bonusurile de gathering folosesc aceeași logică: multiplicator de viteză, timpul = timp de bază ÷ produsul multiplicatorilor (PROVISIONAL: se înmulțesc). Târnăcop 1,40, măr (lemn) 1,10, augmentare 1,10. **Verificat numeric pe host:** buștean 7,00 → 6,36 s (augmentare) → 5,79 s (cu măr, ×1,21); piatră 10,50 → 7,50 s (târnăcop ×1,40) → 6,82 s (târnăcop + augmentare ×1,54). **Schimbare la o regulă veche:** târnăcopul era codat ca timp ×0,6 (~×1,67 viteză), acum e exact +40%. Câmpuri redenumite în `ResourceField` (`pickaxeStoneSpeed`, `appleWoodSpeed`, `augmentGatherSpeed`). **Neverificat:** în joc, cu mâna și mouse-ul.

</details>

# TODO (lista din feedback; nimic nu e făcut încă, doar notat)

Cum se lucrează: bifarea (x) sau editarea fișierului NU pornește nimic. Lucrul începe când spui "go" în chat (sau apeși butonul "Go" de la sfârșitul mesajului meu). Poți scrie "go la 1, 5, 9" sau "go blow".

Marcaj: [ ] de făcut, [?] trebuie clarificat înainte, [test] doar de testat.

<details open>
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
- [ ] [?] Veverițele nu trebuie să iasă din spatele cetii (marginea lumii) și par buguite. De clarificat ce se vede exact.
- [ ] Veverițele sunt colectabile doar ziua.

</details>

<details open>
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

<details open>
<summary><b>Ciclu zi/noapte</b></summary>

- [x] Ziua 5 minute, noaptea 3 minute (făcut, verificat: faza de noapte a durat 180 s). CLAUDE.md și GAME_DESIGN.md actualizate.

</details>

<details open>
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

<details open>
<summary><b>Meniu (Esc)</b></summary>

- [x] Scos butonul „?" și GRAPHICS+F10 din colțul stânga jos: graphics și controalele se fac doar din Options. HOW TO PLAY e acum în Options.
- [x] (făcut, testat prin logică; neverificat vizual) Buton OPTIONS în meniul de pauză, cu 3 secțiuni: Graphics, Controls, General (General: master audio și mouse sensitivity). Graphics = exact ca acum (preset HIGH/MEDIUM/LOW); Controls = exact lista de acum.

</details>

<details open>
<summary><b>Blow</b></summary>

- [x] Blow distruge acum și tufișurile goale din con (nu doar pe cele cu porc). Verificat pe host și client: 1 din 18 eliminat, sincronizat.
- [x] F5 con de probă (făcut, compilat; neverificat vizual de tine). Conul nu mai e tăiat de sol: ochiul lupului e la 3 m, iar jumătatea de jos se oprea la 1,1 m de gură (16 din 28 raze tăiate); acum 28/28 la 9 m, iar un zid tot îl taie.
- [x] Blow: cercul final cu 5% mai mic (rază 6,14 m, era 6,47) și cu 1 m mai în față (7,25 m pe axă, era 6,25). Lungime 9,5 m, deschidere 40,3°.
- [x] Blow (a doua variantă, desenul 2): cercul final la 9,25 m pe axă (2 m mai departe), rază 6,14 m, lungime 11,1 m, deschidere 33,6°. [?] Dacă vrei și zona mai mare, ridic raza.
- [x] F4 a devenit două sfere în jurul lupului (roșu 2,92 m din ochi = slash; galben 1,2 m = zona de aproape).
- [x] Blow concluzionat (testat rigoros pe server, cu 4 jucători, noaptea). Rezultate: porc în con împins 1,9 m (cel mult); porc lângă con: 0; porc după zid: 0; tufiș gol în con: distrus (și la client); tufiș după zid sau în afara conului: neatins; porc ascuns: scos afară, tufiș distrus, porc împins 1,8 m; fân -29 viață din 80; lemn -11 din 150; piatră 0. Nu am verificat vizual cum arată conul.


</details>

<details open>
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
- [ ] Blana (fur) luată din peșteră să nu înceapă să fie folosită instant (acum pornește la ridicare).
- [ ] Floarea de HP: dacă ești la HP maxim, buff-ul doar se pierde (se scurge), nu se păstrează.
- [ ] [TBD, poate genera grief] Porcii pot sparge structurile altui porc, dar durează mai mult (~10 s).
- [ ] Lovitură melee cu ciocanul (poate barosul de demolare), cu cooldown mare, ca să nu poată fi spammată.
- [ ] [TBD] Cu târnăcopul poți sparge butoaiele și primești o resursă random.
- [ ] UI sau animație când porcul ia hit (acum nu se vede clar).
- [ ] Balansare: acum jocul e foarte în favoarea lupului, el câștigă cel mai mult, iar porcii mor mereu.

</details>

<details open>
<summary><b>Din playtest-ul prin Relay (discutat pe 31.12.2026, nimic făcut încă)</b></summary>

**Decis în chat:**
- [x] (31.12.2026, **cod făcut, testat local pe host + 3 clienți Multiplayer Play Mode; NETESTAT pe Relay**) Restart: jucătorii vechi se despawnează ÎNAINTE de reîncărcarea scenei (cauza: ei rămâneau „cu personaj ales" cât timp lobby-ul nou era deja activ, deci meciul pornea imediat și timerul curgea), fiecare jucător nou apare când SCENA LUI s-a încărcat (un client lent nu îi mai ține pe ceilalți), cursorul e liber în lobby și pentru cine nu a ales încă. Verificat: după restart started=False, toți 4 „unchosen", cu 3 din 4 care aleg meciul NU pornește, la al 4-lea pornește; pe clienți cursor liber. Neverificat: Relay real, mouse real pe client, cazul cu un client care se încarcă lent. Mesaj de final: lupul ucis cu pietre acum scrie „The wolf was stoned to death." (înainte „The wolf starved." fix), iar lupul ucis cu pietre vede „You were stoned to death!" (înainte „The wolf ate you!"); verificat doar cauza replicată (Stones), nu textul pe ecran.
- [ ] Lobby / restart (rămas): mesaj vizibil dacă ești mutat înapoi în lobby; de aflat dacă revenirea după ~20 s mai apare (nu a mai apărut în testul local). Reîncărcare curată pentru toți (varianta C), indiferent dacă restartul vine din ecranul de final sau din Esc. Meciul și timpul zilei pornesc abia după ce toți 4 au ales; cine a ales rămâne înghețat. Cursorul se deblochează la intrarea în lobby. Mesaj vizibil dacă ești mutat înapoi. De găsit și cauza blocării (revenire în lobby după ~20 s).
- [x] (31.12.2026, **cod făcut, testat prin scripturi pe host, 4 jucători locali; NETESTAT cu latență reală / Relay / mouse real**) Slash cu detecție pe client: ecranul lupului trimite ce porci și ce veveriță au atins ghearele (`ClientDetect`), serverul acceptă dacă ținta e vie, are personaj ales și e la cel mult `maxAttackRange + lagForgiveness` (3,2 + 2 m, configurabil) de lup; testul propriu al serverului rămâne și el valabil (se adună). **Verificat:** porc la 4,9 m: fără claim 100 → 100 (ratează), cu claim 100 → 75; claim de la 12 m refuzat (75 → 75); `ClientDetect` găsește porcul la ~2,7 m. **Neverificat:** veverițele (același cod, netestat), cu ping real (nu există test care să simuleze latența), claim-ul nu verifică pereții (un client modificat ar putea lovi prin perete în 5,2 m), nu am pus încă feedback instant de hit pe ecranul lupului (vine tot de la server).
- [x] (31.12.2026, **cod făcut, testat pe host (1 jucător), Editor; NETESTAT cu mouse real și pe clienți**) Stone throw: (1) previzualizare a traiectoriei în timpul încărcării (puncte aurii + o bilă unde aterizează), desenată cu aceeași țintire și aceeași viteză ca aruncarea reală (`Hotbar.ShowThrowPreview`); (2) raza de țintire ignoră acum corpul porcului și resursele mici (`Hotbar.SolidRay`), înainte un pebble sau o creangă de sub cruce devenea „ținta". **Cauza „random" găsită (verificat numeric):** piatra aterizează aproape de cruce (0,1–0,7 m) la orice încărcare, DAR unghiul de lansare depinde mult de încărcare: la 18 m, încărcare 5% → 24°, încărcare 100% → 3°. Același punct, traiectorii foarte diferite (lob înalt vs plat), deci „merge ba mai sus ba mai jos". Dacă ținta e prea departe pentru viteza aleasă, piatra pleacă drept și cade în față. **De decis cu tine:** vrei traiectorie mereu plată (încărcarea doar crește distanța) sau o lăsăm cu lob? Neverificat: cum se simte cu mouse-ul, previzualizarea pe ecran real (am văzut doar skill tree-ul în screenshot).
- [x] (31.12.2026, **doar aspect, placeholder; verificat pe host cu screenshot, fără mouse real**) Skill tree: Y deschide ecranul (mouse liber, porcul stă pe loc, Esc/Y îl închid), 3 panouri Hay/Wood/Stone cu 2x4 slot-uri legate prin linii, „+" gri în dreapta jos la fiecare, hover cu text. Nu există puncte și nicio abilitate nu face nimic încă. Numele slot-urilor sunt PROVISIONAL (primul din fiecare = viteza de colectare a resursei, cum ai cerut). Idei de discutat (pro/contra): rucsac cu limită de transport ca skill, HP + regen la Stone, speed/stealth la Hay. **Neverificat:** hover cu mouse real, comportamentul cu Esc, pe clienți.
- [x] (31.12.2026, **doar cod, compilat, 0 erori; hover NEVERIFICAT cu mouse real**) Texte IMGUI: culoarea nu se mai schimbă la hover. La toate atribuirile `normal.textColor` din 10 fișiere (`BuffsPanel`, `BushField`, `DayNightCycle`, `IntroPopup`, `OptionsMenu`, `PigPerks`, `PlayerCharacter`, `ResourceGatherer`, `WolfAttackDebug`, `SkillTreeUI`) am pus `hover` și `active` egale cu `normal`. Regulă nouă în CLAUDE.md. Textele care nu setează deloc culoarea (stil implicit) nu au fost atinse.
- [ ] Slash (rămas): feedback clar de hit și cooldown. Detecție pe client, validată de server cu toleranță (varianta B). Feedback clar de hit și de cooldown. De verificat și cazurile când nu lovește veverițe sau porci nici când stau pe loc.
- [ ] Puncte: 1 punct per veveriță; la porci 3 puncte per noapte supraviețuită (PROVISIONAL, de testat; 5 a fost ideea inițială). Punctele nu expiră. Popup „ai primit X puncte, apasă Y" cu fade out; Y deschide panoul de augmentări (inclusiv GIVE UP). Cardurile rămân random. Cardurile nu se mai deschid automat (jucătorii le apasă fără să citească).
- [ ] Stamină la sprint pentru porci, varianta B: ~5 s de sprint, refacere ~10 s (începe după ~1 s fără sprint), pauză ~2 s dacă bara se golește complet (PROVISIONAL, de ajustat). Înainte de a o fixa, verific viteza lupului față de porcul care sprintează.
- [ ] Locuri sigure: nu trebuie să existe un loc în care un porc poate sta la nesfârșit fără să fie ajuns de lup. Dacă există ascunzători, au limită (lupul le sparge sau porcul e scos după un timp). Obstacole prin care lupul nu poate trece sunt ok, dar fără locuri sigure.
- [ ] Rezoluție: Options > General, listă de rezoluții + fullscreen / windowed, salvate în PlayerPrefs.
- [ ] Stone throw: aruncarea e inconsecventă (piatra încărcată merge uneori mai sus sau în altă parte decât crucea). Cauză probabilă (neconfirmată): `Hotbar.AimDirection` țintește punctul lovit de o rază de la cameră (frunze, tufișuri, ținte la >60 m → fără rază, piatra pleacă drept). De făcut: țintire consecventă + traiectorie/punct de aterizare + aruncarea apare imediat la jucătorul care o aruncă (acum așteaptă serverul). Vezi cercetarea de mai sus.

**De gândit / de decis:**
- [ ] Ziua de 5 min e prea lungă pentru lup (se plictisește în pădure). Direcția aleasă: lupul primește lucruri de făcut ziua; durata se poate scurta (~3 min) dacă nu găsim ceva bun. Casele mai rezistente: abia după ce rezolvăm balansul.
- [ ] Zone ale lupului în pădure: pool de zone, 2–3 apar random pe zi în locuri diferite; fiecare zonă are un efect fix pentru noapte; lupul alege dacă merge sau nu. Exemple: zona copacilor (distruge ~10 copaci → mai mult damage contra lemn), zona focului (suflă focul de câteva ori → noaptea e frig; casele de piatră au nevoie de un foc înăuntru, altfel porcii iau damage în timp). Porcii văd ce efect e activ. Focul din casă e o mecanică nouă (combustibil, durată): de decis separat.
- [ ] Merele de aur se înlocuiesc / se schimbă: playerii nu le găsesc și nu le recunosc. Direcție: perk temporar (doar noaptea/ziua respectivă, ca la lup), maxim unul pe zi (concurență între porci), obiect ușor de găsit (fascicul de lumină sau iconiță). Posibil buff mic permanent. Codul din pom rămâne dezactivat, nu șters. Interfața cu carduri (`PigPerks`) se poate refolosi.
- [ ] Skill tree pentru porci în stil WoW Classic: ~3 ramuri (idee: Constructor, Culegător, Supraviețuitor), trepte care se deschid după N puncte puse în ramură, talent puternic la capăt, reset la fiecare meci. Cardurile de la mere nu fac parte din el. Detaliile le dă utilizatorul. De decis întâi: câte nopți durează un meci (dimensionează arborele).

</details>

<details open>
<summary><b>Pig Skill Tree: Hay Mastery / teleport (discutat 31.12.2026, nimic făcut încă; tot ce e mai jos e PROVISIONAL până la test)</b></summary>

**Structură:** 3 mastery (Hay: Mobility/Stealth, Wood: Construction/Traps, Stone: Combat/Defense), fiecare cu 2 sub-ramuri de 2–3 skill-uri, fără prerequisite complexe. Bonusuri pasive incluse. Meci normal = 3 nopți ≈ 9 puncte (3 pe noapte). Cost: pasive 1, active ~3, plus trepte care se deschid după N puncte puse în ramură (A + C combinate, de testat). Porcul nu trebuie să poată lua jumătate din arbore.
- [ ] **Hay teleport (între propriile grămezi):** F pornește modul de țintire, cerc de ~20 m cu grămezile proprii din range (iconiță F), crosshair pe grămadă + F ca să selectezi. Wind-up 0,75 s (de testat), sunet doar la origine (ca Omen în Valorant). Orice damage primit în wind-up întrerupe teleportul și dă stun; teleportul anulat nu are cooldown. Mișcarea redusă în wind-up (viteza lupului la încărcarea blow-ului, ~10%, de verificat); selecția rămâne cât vrea porcul; mișcarea poate anula selecția doar dacă porcul nu se poate mișca deloc în mod. Teleportul are cooldown, nu e one-way. Latența Relay: serverul acceptă întreruperea cu toleranță mică (~0,1 s).
- [ ] **Grămezi de fân:** doar ale tale; vizibile lupului, dar lupul nu vede cine le deține; nu în case; cooldown la construit; max ~6 (idk, de testat); HP puțin mai mare (un blow distruge mai multe obiecte deodată, tufe + grămezi).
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

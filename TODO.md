# TODO (lista din feedback; nimic nu e făcut încă, doar notat)

Cum se lucrează: bifarea (x) sau editarea fișierului NU pornește nimic. Lucrul începe când spui "go" în chat (sau apeși butonul "Go" de la sfârșitul mesajului meu). Poți scrie "go la 1, 5, 9" sau "go blow".

Marcaj: [ ] de făcut, [?] trebuie clarificat înainte, [test] doar de testat.

## Lobby și conectare
- [x] (făcut, neverificat vizual) Ecranul de alegere: în stânga „THE WOLF" singur, în dreapta „PIGS" cu cele 3 opțiuni, fiecare grup într-un panou cu titlu. Compilat, 0 erori; aspectul pe ecran nu l-am văzut.
- [x] (făcut, verificat) În lobby nimeni nu se mișcă până nu începe meciul. Interpretat „până alege lumea” ca „până începe meciul”: cu lobby plin (4 jucători) începe imediat ce aleg toți; cu mai puțini, după vot. Testat: gazda a ales lupul și rămâne înghețată (frozen=True), după ce toți aleg meciul începe și se deblochează (frozen=False).
- [x] (testat local, nu pe Relay) „Taken”: fiecare client vede ocupate opțiunile celorlalți și liberă pe a lui (testat cu 3 clienți, 3 ecrane). Pe Relay real nu am testat; folosește aceeași replicare (NetworkVariable), deci probabil la fel.

## Lup, slash, hitbox
- [x] Lupul nu mai poate trece de ceață (făcut): ținut cu 2,4 m în spatele graniței ziua, ca să stea cu ochii în spatele benzii de ceață (verificat: pus 0,2 m în afara graniței, relocat la 3,2 m în spate). Setarea: ForestZone.wolfInset.
- [x] Cât timp lupul își umple sau suflă blow-ul, nu poate schimba slotul (SLASH/BLOW), nici cu rotița (verificat prin cod pe lupul real).
- [x] Conul de blow: baza finală cu 15% mai mică (rază 5,2 m, era 6,14 m), 10,25 m în față pe axă, lungime 11,5 m, deschidere 27°.
- [test] Veverița nu se prinde uneori cu slash, deși lovitura e fix pe ea. S-a stricat hitbox-ul?
- [test] Hitbox în general: uneori un hit fix pe veveriță nu se înregistrează.
- [test] Porcii nu pot fi loviți uneori de lup, deși slash-ul e pe ei (raportat de jucători în test). De verificat pe client real, cu latență.

## Veverițe
- [x] (făcut, verificat) Veverițele nu mai trec prin ceață: rămân la cel puțin 3 m în spatele graniței (măsurat 3,1 la 3,7 m în 55 s de mers).
- [ ] [?] Veverițele nu trebuie să iasă din spatele cetii (marginea lumii) și par buguite. De clarificat ce se vede exact.
- [ ] Veverițele sunt colectabile doar ziua.

## Construcții
- [x] Repair (făcut): R (ținut) repară piesa ta avariată oricând te uiți la ea, fără ciocan selectat; promptul apare și el fără ciocan. Neverificat pe ecran (am schimbat condițiile, nu am testat interactiv).
- [x] (tăiat) Testul „a dispărut repair-ul?": problema a fost identificată și rezolvată de tine pe 25.12. Nu mai e de testat.

## Aspect / UI
- [x] Flash alb atenuat (făcut): porc, construcții și veveriță flashează acum gri deschis (0,6) în loc de alb pur. Neverificat vizual.
- [x] Porcii cu 10% mai mici (făcut, verificat numeric): colider 1,8 m înălțime (era 2,0), rază 0,45 (era 0,49), model scalat 0,9, ochii la 1,53 m (era 1,70). Lupul neschimbat (3,4 m). Valoarea e în Inspector: pigBodyScale.
- [x] (înlocuit de panoul BUFFS deasupra barei de foame, vezi Construcții) Meniu de buff-uri.
- [ ] [DISCUȚIE] Porcii au nevoie de ceva cu care scalează (progresie/buff-uri permanente). De stabilit împreună.
- [x] (făcut, testat prin numere) Tasta F4: cerc vizibil care arată raza de hit a slash-ului (în locul vederii F3 cu cutii, care nu se înțelege). Cercul e în jurul lupului. F3 rămâne (la latitudinea mea, dacă ajută la teste).
- [x] (făcut, testat prin numere) Tasta F5: con de probă al blow-ului, vizibil MEREU în fața lupului cât timp e pornit (chiar fără să dai blow), iar la a doua apăsare dispare. Scop: să vezi exact cât de mare e blow-ul și unde se oprește (ce blochează conul).

## Ciclu zi/noapte
- [x] Ziua 5 minute, noaptea 3 minute (făcut, verificat: faza de noapte a durat 180 s). CLAUDE.md și GAME_DESIGN.md actualizate.

## Mișcare
- [x] Copaci (făcut): trunchiul are acum un vârf ascuțit (MeshCollider din cod, con de 65°) și TrunkSlide împinge jucătorul în lături dacă ajunge pe vârf. Verificat pe pigul real: lăsat exact peste vârf și lateral, ajunge jos (y=1,08). Cauza reală: capsula trunchiului avea vârf rotunjit pe care se putea sta la 4,2-7,7 m; o piatră (până la 3,9 m) + săritura de 1,2 m ajungea acolo. Coroana și frunzele neschimbate. Neverificat: cum se simte la mers pe lângă copaci.
- [x] Uncrouch sub acoperiș (făcut): jucătorul rămâne ghemuit cât timp corpul în picioare ar atinge ceva solid. Testat pe pigul real: cu Ctrl eliberat sub un tavan la 1,4 m rămâne ghemuit (înălțime 1,0), iar după ce tavanul dispare se ridică (2,0). Același cod e și la lup, dar neîncercat separat pe lup.

## Lup: feel și abilități
- [x] „Super sprint" se numește TURBO în UI, doar pentru moment (se poate schimba oricând; alte idei: DASH, RUSH, GALLOP, POUNCE, HUNT, SURGE).
- [ ] Când lupul dă slash primește slow: adăugăm un mic screen shake la slash.
- [ ] [DISCUȚIE] Lupul vs. etajul 2: porcii se urcă la etajul 2 (pe scară), iar lupul sare să dea hit dar uneori nu ajunge. De găsit cum poate lovi etajul 2 (lupul pe scară? sau reach mai mare/săritură ajutată?). Se decide după ce vedem ce se simte bine; scara pentru lup rămâne o opțiune.

## Audio
- [ ] Muzică (zi/noapte). Trebuie căutată sau făcută de tine; poate facem sunete proprii împreună și le edităm.
- [ ] Sunete: hit pe porc/zid/veveriță, pași, ambient.

## Tutorial
- [ ] Tutorial scurt la începutul zilei 1, ca indicii pe ecran, de exemplu „Find hay, wood or stone to build your house". Stil: balon de benzi desenate ca în desenul tău, care arată spre resursa din lume (grămada de fân + „Hay"), doar în prima zi, aproximativ primul minut, ca jucătorii să învețe ce sunt resursele. Același tip de balon pentru lemn și piatră.

## Pentru mai târziu
- [ ] Ecran de final cu statistici (mai târziu).
- [ ] Indicator permanent de obiectiv pe ecran: NU acum, ecranul e prea plin.

## Meniu (Esc)
- [x] Scos butonul „?" și GRAPHICS+F10 din colțul stânga jos: graphics și controalele se fac doar din Options. HOW TO PLAY e acum în Options.
- [x] (făcut, testat prin logică; neverificat vizual) Buton OPTIONS în meniul de pauză, cu 3 secțiuni: Graphics, Controls, General (General: master audio și mouse sensitivity). Graphics = exact ca acum (preset HIGH/MEDIUM/LOW); Controls = exact lista de acum.

## Blow
- [x] Blow distruge acum și tufișurile goale din con (nu doar pe cele cu porc). Verificat pe host și client: 1 din 18 eliminat, sincronizat.
- [x] F5 con de probă (făcut, compilat; neverificat vizual de tine). Conul nu mai e tăiat de sol: ochiul lupului e la 3 m, iar jumătatea de jos se oprea la 1,1 m de gură (16 din 28 raze tăiate); acum 28/28 la 9 m, iar un zid tot îl taie.
- [x] Blow: cercul final cu 5% mai mic (rază 6,14 m, era 6,47) și cu 1 m mai în față (7,25 m pe axă, era 6,25). Lungime 9,5 m, deschidere 40,3°.
- [x] Blow (a doua variantă, desenul 2): cercul final la 9,25 m pe axă (2 m mai departe), rază 6,14 m, lungime 11,1 m, deschidere 33,6°. [?] Dacă vrei și zona mai mare, ridic raza.
- [x] F4 a devenit două sfere în jurul lupului (roșu 2,92 m din ochi = slash; galben 1,2 m = zona de aproape).
- [x] Blow concluzionat (testat rigoros pe server, cu 4 jucători, noaptea). Rezultate: porc în con împins 1,9 m (cel mult); porc lângă con: 0; porc după zid: 0; tufiș gol în con: distrus (și la client); tufiș după zid sau în afara conului: neatins; porc ascuns: scos afară, tufiș distrus, porc împins 1,8 m; fân -29 viață din 80; lemn -11 din 150; piatră 0. Nu am verificat vizual cum arată conul.


## Mere de aur și augmentări pentru porci
- [x] Fix hover: textul „or join with a code", CREATIVE MODE, FPS counter și HUD-ul nu mai schimbă culoarea sub mouse (hover/active = culoarea normală). Neverificat vizual cu mouse-ul real.
- [x] Eroarea „invalid environment name provided": proiectul Unity Cloud rămăsese legat de „labubu" (arhivat). Re-legat la „Come here little piggy" + `SetEnvironmentName("production")`. **Verificat:** Host online în Editor dă cod (DJ8HLF). Neverificat: build pe alt PC.
- [x] Conul de blow cu 30% mai puțin opac (`blowTintSoft` 0.056).
- [x] Mere de aur (`GoldenApples`): max 2 pe zi (șanse 0/1/2 = 20/40/40%), doar ziua, dispar noaptea, E ținut ca la floare. **Verificat:** spawn pe host, număr 1.
- [x] Carduri de augmentare (`PigPerks`): 3 carduri după 0.5 s, GIVE UP, fără timeout. Efecte: BIGGER ROCK (piatră ×1.7, +2 s stun, cooldown ×2), SMALLER (−25% corp+hitbox), FASTER GATHERING (−10% timp), SLOW HUNGER (−15%), QUICK REPAIR (3 s), LIGHT FEET (+6% viteză). **Verificat numeric:** oferta apare (carduri 5,4,1), scară 0.9→0.675, cooldown 5→10, înălțime 1.8→1.35. **Neverificat:** aspectul cardurilor pe ecran, click/taste 1-3, gathering/hunger/repair în joc, lupta cu piatra mare, afișarea în panoul V.
- [x] Mărul de aur crește acum în pom (loc extra de ramură: merele normale nu scad, 90 normale + 2 de aur), auriu cu lumină. Cade singur după 12–30% din zi sau e doborât cu piatra; cade ca un măr normal, stă pe jos până la sfârșitul zilei, apoi dispare. **Verificat (host):** 92 sloturi (90 normale + 2), activare, doborât cu piatră, cade și aterizează, mâncat → oferta de carduri se deschide. **Neverificat:** aspectul auriu/lumina în joc, căderea naturală după timp, dispariția la noapte.

## Stone throw: de îmbunătățit (cercetare, de decis)
- [ ] Idei găsite (forumuri/devlog-uri, nu un standard): **1)** linie de traiectorie în timpul încărcării (simulezi arcul cu gravitația și îl desenezi cu LineRenderer) sau măcar un punct de aterizare; **2)** aim assist mic (dacă ținta e la <~30° de cruce, corectează ușor spre ea, ca în Pistol Whip); **3)** putere independentă de viteza de mers (la noi deja e); **4)** încărcare cu feedback clar (bară/sunet crescând) ca să se simtă „arc întins"; **5)** zoom cu click dreapta mai util: acum nu dă precizie, doar FOV și mouse mai lent; **6)** atenție: încărcarea adaugă delay, deci timpul de încărcare să rămână scurt (acum 1 s).
- Surse: [Improving grabbing and throwing](https://eden-dev.itch.io/3d-game-project/devlog/735663/improving-grabbing-and-throwing-game-mechanic), [Previewing object trajectory (Unity forum)](https://discussions.unity.com/t/previewing-object-trajectory/67172), [Predicting trajectories with physics simulations](https://medium.com/nerd-for-tech/unity-physics-predicting-trajectories-with-physics-simulations-e374fe67be56), [Input scheme for throwing](https://discussions.unity.com/t/input-scheme-for-throwing-items-in-top-down-2d-game/651211), [Trajectory Toss (GitHub)](https://github.com/DavianMachete/Trajectory-Toss).

## De adăugat (cerut pe 27.12.2026, nimic făcut încă)
- [ ] [TBD] Upgrade-urile porcilor: la test, jucătorii n-au găsit niciun măr de aur pe jos, doar în pom, necopt, și l-au doborât degeaba. Trebuie o diferență clară între „măr de aur" și „măr roșu care se coace" (alt aspect, un indiciu de la distanță). Idee: skill tree simplu, iar la fiecare noapte supraviețuită primești 5 puncte. Lupul face 3 upgrade-uri pe zi, iar porcii aproape niciunul.
- [ ] Building: un porc poate construi un acoperiș dacă e atașat de alt acoperiș cu perete (max 1 în lateral). [DE LĂMURIT cu utilizatorul]
- [ ] Blana (fur) luată din peșteră să nu înceapă să fie folosită instant (acum pornește la ridicare).
- [ ] Floarea de HP: dacă ești la HP maxim, buff-ul doar se pierde (se scurge), nu se păstrează.
- [ ] [TBD, poate genera grief] Porcii pot sparge structurile altui porc, dar durează mai mult (~10 s).
- [ ] Lovitură melee cu ciocanul (poate barosul de demolare), cu cooldown mare, ca să nu poată fi spammată.
- [ ] [TBD] Cu târnăcopul poți sparge butoaiele și primești o resursă random.
- [ ] UI sau animație când porcul ia hit (acum nu se vede clar).
- [ ] Balansare: acum jocul e foarte în favoarea lupului, el câștigă cel mai mult, iar porcii mor mereu.

## Rămase de mai înainte (puncte deschise păstrate)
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

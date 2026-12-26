# TODO (lista din feedback; nimic nu e făcut încă, doar notat)

Cum se lucrează: bifarea (x) sau editarea fișierului NU pornește nimic. Lucrul începe când spui "go" în chat (sau apeși butonul "Go" de la sfârșitul mesajului meu). Poți scrie "go la 1, 5, 9" sau "go blow".

Marcaj: [ ] de făcut, [?] trebuie clarificat înainte, [test] doar de testat.

## Lobby și conectare
- [ ] [?] Ecranul de alegere a personajului: 2 categorii. În stânga „THE WOLF", singur; în dreapta „PIGS" (titlu deasupra) cu cele 3 opțiuni dedesubt.
- [ ] [?] În lobby jucătorii nu se pot mișca până nu alege toată lumea personajul. (Până când exact: toți au ales, sau până la start?)
- [test] Un jucător conectat prin Relay a ales un caracter: apare „taken" la ceilalți?

## Lup, slash, hitbox
- [x] Lupul nu mai poate trece de ceață (făcut): ținut cu 2,4 m în spatele graniței ziua, ca să stea cu ochii în spatele benzii de ceață (verificat: pus 0,2 m în afara graniței, relocat la 3,2 m în spate). Setarea: ForestZone.wolfInset.
- [x] Cât timp lupul își umple sau suflă blow-ul, nu poate schimba slotul (SLASH/BLOW), nici cu rotița (verificat prin cod pe lupul real).
- [x] Conul de blow: baza finală cu 15% mai mică (rază 5,2 m, era 6,14 m), 10,25 m în față pe axă, lungime 11,5 m, deschidere 27°.
- [test] Veverița nu se prinde uneori cu slash, deși lovitura e fix pe ea. S-a stricat hitbox-ul?
- [test] Hitbox în general: uneori un hit fix pe veveriță nu se înregistrează.
- [test] Porcii nu pot fi loviți uneori de lup, deși slash-ul e pe ei (raportat de jucători în test). De verificat pe client real, cu latență.

## Veverițe
- [ ] [?] Veverițele nu trebuie să iasă din spatele cetii (marginea lumii) și par buguite. De clarificat ce se vede exact.
- [ ] Veverițele sunt colectabile doar ziua.

## Construcții
- [x] Repair (făcut): R (ținut) repară piesa ta avariată oricând te uiți la ea, fără ciocan selectat; promptul apare și el fără ciocan. Neverificat pe ecran (am schimbat condițiile, nu am testat interactiv).
- [test] A dispărut partea de repair la construcții? (De verificat dacă a existat și ce anume face.)

## Aspect / UI
- [x] Flash alb atenuat (făcut): porc, construcții și veveriță flashează acum gri deschis (0,6) în loc de alb pur. Neverificat vizual.
- [x] Porcii cu 10% mai mici (făcut, verificat numeric): colider 1,8 m înălțime (era 2,0), rază 0,45 (era 0,49), model scalat 0,9, ochii la 1,53 m (era 1,70). Lupul neschimbat (3,4 m). Valoarea e în Inspector: pigBodyScale.
- [ ] Meniu de buff-uri jos în dreapta: buff-uri active, temporare și permanente, pentru lup și pentru porc. Acum există: Apple (porc, +viteză la strâns piatră, 15 s) și perk-urile veveriței (lup, permanente și pentru noaptea următoare). Blana și super sprint de discutat dacă intră.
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

## Adăugate la sfârșitul zilei de 26.12.2026 (nimic făcut încă)
### Veverițe și perk-uri
- [ ] După 3 veverițe mâncate pe zi, nu mai apare fereastra de augmentări (perk cards) la următoarea.
- [ ] [DISCUȚIE] Poate nu fiecare veveriță să dea augmentări (și așa sunt doar 3 de prins).
- [ ] [DISCUȚIE, maybe] Reluăm ideea ca fiecare animal să dea un buff anume: iepure = jump boost sau sprint, veveriță = damage contra lemn; pentru piatră de stabilit.

### Construcții
- [ ] Opțiune de REPLACE: ți-ai făcut baza din fân repede și vrei să urci la lemn sau piatră (înlocuiești piesa, nu o demolezi și refaci).
- [ ] Cooldown la repair.
- [ ] Capcane: în tab-ul de Hay un „cover up", ca să acoperi capcanele (se leagă de capcanele / sabotajul între porci, încă nehotărâte în GAME_DESIGN).

### Combat și tufișuri
- [ ] Un porc lovit cu slash cât e în tufiș e scos din tufiș.

### Aspect / UI
- [ ] Niciun text peste care dai hover nu își mai ia highlight. [?] Toate textele din joc (etichete, cronometru, HUD)? Timerul e deja reparat; verific restul.

### Viață și noapte (DISCUȚIE, încă nehotărâte)
- [ ] [DISCUȚIE] Sistem de healing pentru ambele tabere. Idee: porcii pot mânca flori rare. Pentru lup, de stabilit.
- [ ] [DISCUȚIE] Ciuperci care dau night vision, și noaptea mai greu de văzut pentru porci.

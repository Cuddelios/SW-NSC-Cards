Ich habe die aktuelle Stärkewertberechnung in `GnM Gegner V2` einschließlich der Formeln, der manuell festgelegten Schadenswerte, der Angriffsfertigkeiten und der Bonuswerte aller 95 Gegner untersucht.

**Die grundsätzliche Idee deiner bisherigen Berechnung ist sinnvoll.** Sie berücksichtigt offensive und defensive Eigenschaften sowie zusätzliche Fähigkeiten. Allerdings gibt es sowohl technische Fehler als auch konzeptionelle Schwächen. Insbesondere die inzwischen eingeführte Wundenkapazität fehlt vollständig.

Ich würde die Berechnung weiterentwickeln, ohne das bisherige Bewertungssystem vollständig zu verwerfen.

# **1. Analyse der bisherigen Formel**

Die aktuelle Formel in Spalte AL lautet am Beispiel von Zeile 2:

```
=(M2+(N2-1)+(L2-3)+AI2+AJ2+AK2)
*(1+IF(Gegner!F2=2;0,5;0))
```

Sie setzt sich folgendermaßen zusammen:

| Spalte | Eigenschaft       | Gewichtung                        |
| ------ | ----------------- | --------------------------------- |
| M      | Robustheit        | 1 Punkt je Robustheit             |
| N      | Rüstung           | Rüstung −1                        |
| L      | Parade            | Parade −3                         |
| AI     | Schadenswert      | Gewichteter Durchschnittsschaden  |
| AJ     | Bonus 1           | (KO + WI) / 8                     |
| AK     | Bonus 2           | Manuell festgelegter Bonus        |
| F      | Wildcard          | Gesamtergebnis × 1,5              |
| AS     | Wundenkapazität   | Nicht berücksichtigt              |
| AT     | Sonderfähigkeiten | Nicht ausdrücklich berücksichtigt |
| R      | Größe             | Nur indirekt über Robustheit      |

Die Formel ist übersichtlich, aber einige Eigenschaften werden zu stark, andere zu schwach gewichtet.

# **2. Festgestellte technische Fehler**

| Problem                                                   | Auswirkung                                                                                |
| --------------------------------------------------------- | ----------------------------------------------------------------------------------------- |
| Falsche Zeilenreferenzen in AL                            | Teilweise wird der Wildcard-Status eines anderen Gegners verwendet.                       |
| Angriffsfertigkeit teilweise manuell                      | Änderungen an Fertigkeiten werden nicht automatisch übernommen.                           |
| Angriffsfertigkeit teilweise per Textauswertung           | Zweistellige Würfelwerte wie d10 und d12 können falsch ausgelesen werden.                 |
| Zaubern und Glaube fehlen in der automatischen Ermittlung | Magische Gegner werden unterschätzt.                                                      |
| Athletik fehlt in der automatischen Ermittlung            | Wurfwaffen werden nicht ausreichend berücksichtigt.                                       |
| Keine Begrenzung des Stärkewertes                         | Ergebnisse von 0 bis 13 statt 1 bis 11.                                                   |
| Bonuswerte nicht aktualisiert                             | Die überarbeiteten Talente und Sonderfähigkeiten werden nicht zuverlässig berücksichtigt. |

Beispielsweise verwendet der Runenschmied in Zeile 3 den Wildcard-Status aus F11. Momentan führt das nicht zu einem falschen Ergebnis, weil beide Wildcards sind. Bei späteren Änderungen kann das jedoch zu Fehlern führen.

# **3. Durchschnittsschaden (AG)**

Die bisherigen Durchschnittsschadenswerte berücksichtigen explodierende Würfel offenbar nicht systematisch.

Bei Savage Worlds ergibt sich der mathematische Erwartungswert eines explodierenden Würfels aus:

\\[ E(W_n)=\frac{n(n+1)}{2(n-1)} \\]

Damit ergeben sich folgende Durchschnittswerte:

Normaler Würfel

Explodierender Würfel

W4

2,50

3,33

W6

3,50

4,20

W8

4,50

5,14

W10

5,50

6,11

W12

6,50

7,09

### **Beispiele für Waffen aus deinem Gegnersystem**

| Waffenschaden | Normaler Mittelwert | Mit explodierenden Würfeln |
| ------------- | ------------------- | -------------------------- |
| 2W6           | 7,00                | 8,40                       |
| 2W8           | 9,00                | 10,29                      |
| ST W6 + W4    | 6,00                | 7,53                       |
| ST W8 + W6    | 8,00                | 9,34                       |
| ST W10 + W8   | 10,00               | 11,25                      |
| ST W12 + W10  | 12,00               | 13,20                      |
| ST W12 + W12  | 13,00               | 14,18                      |

Ich würde AG anhand der tatsächlichen Hauptwaffe beziehungsweise der primären Schadensmacht neu bestimmen.

Panzerbrechung sollte separat bewertet werden, da sie nicht den eigentlichen Schaden erhöht.

# **4. Angriffsfertigkeit und Schadenswert (AH und AI)**

Die aktuelle Formel für den Schadenswert lautet:

```
=AG2*(((AH2-3)+2)/AH2)
```

Vereinfacht ergibt das:

\\[ Schadenswert=Schaden\cdot\left(1-\frac1{Fertigkeitswürfel}\right) \\]

Das Problem ist, dass diese Formel keine tatsächliche Trefferwahrscheinlichkeit abbildet.

Ein Gegner mit W4 erhält bereits 75 % seines Schadenswertes, obwohl er als Statist bei einem unmodifizierten Fernkampfangriff nur zu 25 % trifft.

### **Trefferwahrscheinlichkeit gegen Zielwert 4**

Bisheriger Faktor

Statist

Wildcard

W4

75,0%

25,0%

62,5%

W6

83,3%

50,0%

75,0%

W8

87,5%

62,5%

81,3%

W10

90,0%

70,0%

85,0%

W12

91,7%

75,0%

87,5%

Ohne Angriffsmodifikatoren. Wildcards verwenden zusätzlich ihren Wildcard-W6.

Ich würde deshalb eine tatsächliche Trefferwahrscheinlichkeit verwenden und auch die Wahrscheinlichkeit einer Steigerung berücksichtigen.

\\[ Offensive=P(Treffer)\cdot Schaden \\]

\\[ +P(Steigerung)\cdot4{,}2 \\]

Die 4,2 entsprechen dem Durchschnitt des zusätzlichen explodierenden W6 bei einer Steigerung.

Für Nahkämpfer würde ich eine gegnerische Referenzparade von 5 annehmen, für Fernkämpfer und die meisten offensiven Zauber einen Zielwert von 4.

# **5. Robustheit, Parade und Rüstung**

Diese drei Eigenschaften sollten unterschiedlich gewichtet werden.

### **Robustheit**

Die Robustheit ist eine der wichtigsten Eigenschaften, da Schaden unterhalb dieses Wertes wirkungslos bleibt.

Eine Erhöhung von Robustheit 5 auf 6 hat jedoch nicht dieselbe relative Auswirkung wie eine Erhöhung von 15 auf 16.

### **Rüstung**

Rüstung erhöht zwar die effektive Robustheit, kann aber durch Panzerbrechung oder angesagte Ziele teilweise umgangen werden.

Deshalb würde ich einen Rüstungspunkt mit beispielsweise **0,75 Punkten** statt einem vollständigen Punkt bewerten.

### **Parade**

Die Parade schützt vor Nahkampfangriffen, aber normalerweise nicht vor Fernkampfangriffen. Sie sollte daher weniger stark gewichtet werden als die Robustheit.

Mein Vorschlag für eine einfache defensive Grundbewertung wäre:

\\[ D=Ro+0{,}75\cdot Rü+0{,}75\cdot(Pa-2) \\]

| Eigenschaft           | Gewichtung |
| --------------------- | ---------- |
| Robustheit            | 1,00       |
| Rüstung               | 0,75       |
| Parade oberhalb von 2 | 0,75       |

Diese Gewichtung ist eine vorgeschlagene Balancing-Konvention, keine offizielle Savage-Worlds-Regel.

# **6. Wundenkapazität und Wildcards**

Hier sehe ich den größten Änderungsbedarf.

Die bisherige pauschale Erhöhung um 50 % für Wildcards vermischt mehrere unterschiedliche Vorteile:

- Zusätzlicher Wildcard-Würfel.
- Drei zusätzliche Wunden.
- Bessere Erholung von Angeschlagen.
- Möglicher Einsatz von Bennys zum Schadenswegstecken.

Den Wildcard-Würfel haben wir bereits in der Trefferwahrscheinlichkeit berücksichtigt. Die Wundenkapazität würde ich ausschließlich auf die defensive Bewertung anwenden.

Als erste Näherung schlage ich folgende Faktoren vor:

0 Wunden

× 1,00

1 Wunden

× 1,25

2 Wunden

× 1,50

3 Wunden

× 1,75

4 Wunden

× 2,00

5 Wunden

× 2,25

6 Wunden

× 2,50

\\[ D\_{Wunden}=D\cdot(1+0{,}25\cdot Wunden) \\]

Ich würde nicht einfach die Verteidigung mit der Anzahl der erforderlichen Wunden multiplizieren. Durch Wundabzüge werden Gegner zunehmend geschwächt, und einzelne Angriffe können mehrere Wunden verursachen.

### **Größenmodifikation**

Große Gegner profitieren bereits von höherer Robustheit und zusätzlichen Wunden. Gleichzeitig sind sie leichter zu treffen.

Daher würde ich den Größenmodifikator zusätzlich bei der Verteidigung berücksichtigen.

| Größe      | Vorgeschlagener Verteidigungsfaktor |
| ---------- | ----------------------------------- |
| tiny       | 1,30                                |
| very small | 1,20                                |
| small      | 1,10                                |
| Normal     | 1,00                                |
| large      | 0,85                                |
| huge       | 0,70                                |
| gigantic   | 0,55                                |

Diese Faktoren sind bewusst vereinfachte Näherungen für die Größenmodifikatoren beim Angriff.

# **7. Bonus 1 – Konstitution und Willenskraft**

Die aktuelle Formel lautet:

```
=((I2/2)+(K2/2))/4
```

Das entspricht:

\\[ Bonus_1=\frac{KO+WI}{8} \\]

Die Konstitution ist allerdings bereits über die Robustheit berücksichtigt. Eine zusätzliche Gewichtung ist nur wegen Konstitutionsproben, etwa beim Schadenswegstecken, sinnvoll.

Willenskraft ist dagegen wichtig für die Erholung von Angeschlagen.

Ich würde Bonus 1 deshalb beibehalten, aber etwas anders gewichten:

\\[ Bonus_1=\frac{WI}{4}+ \begin{cases} KO/8 & \text{Wildcard}\\\ 0 & \text{Statist} \end{cases} \\]

# **8. Bonus 2 – Talente, Mächte und Sonderfähigkeiten**

Momentan liegen die manuell festgelegten Werte überwiegend zwischen 1 und 4, teilweise bei 6. Bei einigen Gegnern fehlen sie ganz.

Beispielsweise haben der Großvater, der Archivmagier und der Automaton jeweils einen Bonus von 3, obwohl ihre Fähigkeiten sehr unterschiedliche Kampfauswirkungen haben.

Ich würde dafür einen festen Bewertungskatalog im Tabellenblatt `helpers` einführen.

### **Vorgeschlagene Talentwerte**

| Talent                 | Bonus          |
| ---------------------- | -------------- |
| Beidhändig             | 0,5            |
| Beidhändiger Kampf     | 1,5            |
| Beidhändiger Fernkampf | 1,5            |
| Rundumschlag           | 1,5            |
| Schneller Angriff      | 1,5            |
| Blitzschneller Angriff | zusätzlich 1,0 |
| Schnellfeuer           | 1,5            |
| Meisterschütze         | 1,0            |
| Berserker              | 1,5            |
| Schnell                | 0,5            |
| Anführer               | 0,5            |
| Aufwiegler             | 1,0            |
| Aufmerksamkeit         | 0,25           |
| Naturbursche           | 0,25           |

### **Vorgeschlagene Sonderfähigkeitswerte**

| Sonderfähigkeit                           | Bonus                |
| ----------------------------------------- | -------------------- |
| Konstrukt                                 | 2,0                  |
| Zäh                                       | 2,0                  |
| Fliegen                                   | 1,5                  |
| Anspringen                                | 1,0                  |
| Furchterregend                            | 1,5                  |
| Nachtsicht                                | 0,5                  |
| Feuerresistenz                            | 0,5                  |
| Immunität gegen Feuer                     | 1,0                  |
| Unverwundbarkeit gegen physischen Schaden | 4,0\*                |
| Widerstandsfähig                          | Über Wundenkapazität |
| Sehr Widerstandsfähig                     | Über Wundenkapazität |
| Rein erzählerische Fähigkeiten            | 0                    |

*Unverwundbarkeit benötigt zusätzlich eine besondere Kennzeichnung. Gegen eine Gruppe ohne magische Angriffe kann der Schatten wesentlich gefährlicher sein, als es ein einzelner Stärkewert ausdrücken kann.*

### **Vorgeschlagene Bewertung der Mächte**

| Art der Macht             | Bonus                   |
| ------------------------- | ----------------------- |
| Primäre Schadensmacht     | Bereits im Schadenswert |
| Zusätzliche Schadensmacht | 0,5                     |
| Flächenschaden            | 1,5                     |
| Betäubung                 | 1,5                     |
| Furcht                    | 1,0                     |
| Unsichtbarkeit            | 2,0                     |
| Teleport                  | 1,0                     |
| Beschwörung               | 2,0                     |
| Eigenschaft erhöhen       | 1,0                     |
| Illusion                  | 1,0                     |
| Telekinese                | 1,0                     |
| Bann                      | 1,0                     |

Auch zusätzliche Waffen sollten nur dann einen Bonus erhalten, wenn sie einen tatsächlichen taktischen Vorteil bieten. Zwei identische Waffen allein verdoppeln nicht die Kampfstärke.

# **9. Mein Vorschlag für die neue Gesamtformel**

**Offensive**

Durchschnittsschaden × Trefferwahrscheinlichkeit + Steigerungsschaden

\+

**Defensive**

(Robustheit + gewichtete Rüstung + gewichtete Parade) × Wundenfaktor × Größenfaktor

\+

**Bonus 1**

Willenskraft und gegebenenfalls Konstitution

\+

**Bonus 2**

Talente, Sonderfähigkeiten, Mächte und taktische Vorteile

### **Stärkewert (Rohwert)**

# **10. Interaktiver Vergleich**

Mit diesem Rechner kannst du die vorgeschlagene Gewichtung ausprobieren, bevor wir die Tabelle umstellen.

### **Stärkewert-Rechner**

Wildcard

NahkampfFernkampf / Magie

Robustheit6

Rüstung2

Parade6

Wundenkapazität3

AngriffsfertigkeitW8

GrößeNormal

Durchschnittsschaden8.4

Bonus 22

Konstitution

W8

Willenskraft

W6

Gewichtung je zusätzlicher Wunde25 %

Bisheriger Rohwert

# **31,65**

Neuer Rohwert

# **29,41**

Offensive

6,53

Defensive

18,38

Bonus 1

2,50

Bonus 2

2,00

Trefferwahrscheinlichkeit66.7 %

Treffer mit Steigerung22.2 %

Zurücksetzen

# **11. Umrechnung in Stärkewert und Spielkartenwert**

Ich würde weiterhin zwischen dem mathematischen Rohwert und dem Wert auf der Spielkarte unterscheiden.

| Stärkewert | Gegnerkategorie     |
| ---------- | ------------------- |
| 1          | Weitgehend harmlos  |
| 2          | Sehr schwach        |
| 3          | Schwacher Gegner    |
| 4          | Normaler Gegner     |
| 5          | Erfahrener Gegner   |
| 6          | Starker Gegner      |
| 7          | Elitegegner         |
| 8          | Sehr starker Gegner |
| 9          | Zwischenboss        |
| 10         | Boss                |
| 11         | Endboss             |

Den Divisor und den Offset würde ich erst festlegen, nachdem alle 95 Gegner mit der neuen Formel probeweise berechnet wurden. Dadurch können wir die Verteilung der Stärkewerte kontrollieren und sinnvoll kalibrieren.

Der Spielkartenwert sollte anschließend auf seinen vorgesehenen Wertebereich begrenzt werden. Das dürfte auch bei der späteren Behebung der Farbfehler helfen.

# **12. Empfohlene Umsetzung**

| Spalte  | Bezeichnung                   | Änderung               |
| ------- | ----------------------------- | ---------------------- |
| AG      | Durchschnittsschaden          | Neu bestimmen          |
| AH      | Angriffsfertigkeit            | Automatisch ermitteln  |
| AI      | Offensive                     | Neue Formel            |
| AJ      | Bonus 1                       | Neue Gewichtung        |
| AK      | Bonus 2                       | Bewertungskatalog      |
| AL      | Stärkewert Rohwert            | Neue Gesamtformel      |
| AM      | Stärkewert neu                | Skalierung 1–11        |
| AN      | Stärkewert alt                | Als Vergleich erhalten |
| AU      | Defensive                     | Neue Spalte            |
| AV      | Trefferwahrscheinlichkeit     | Neue Spalte            |
| AW      | Steigerungswahrscheinlichkeit | Neue Spalte            |
| AX      | Angriffsart                   | Neue Spalte            |
| helpers | Bewertungsparameter           | Erweiterung            |

**Ich würde zunächst eine parallele Probeberechnung für alle 95 Gegner durchführen**, damit wir die bisherigen und die neuen Stärkewerte direkt vergleichen können. Erst nach dieser Kalibrierung würde ich die Werte auf den Spielkarten umstellen.

Die vorgeschlagenen Gewichtungen sind noch nicht durch Spieltests validiert. Insbesondere der Wundenfaktor, der Größenfaktor und die Bewertung der Sonderfähigkeiten sollten anhand deiner Gegnerverteilung überprüft werden.

Die Tabelle wurde bei dieser Untersuchung nicht verändert.
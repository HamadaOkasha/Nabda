# Source of eg-qena.json

Egypt, Qena governorate, its nine centres (spec 1.2), their 9 cities and 140 villages. Checked on 2026-12-26.

## Sources

1. OCHA COD-AB "Egypt administrative level 0-3 boundaries", version 01 (17 April 2025), from CAPMAS and SALB:
   <https://data.humdata.org/dataset/cod-ab-egy>. Level 3. Codes are `EG-` plus its CAPMAS code.
2. Arabic Wikipedia, the article of each village, which names its centre: <https://ar.wikipedia.org>.

A village is listed when both give the same name (ignoring hamza, taa marbuta, yaa and spaces) under the same centre.
The Arabic spelling is that of source 2. The English names are **our own transliterations**, not taken from a
source: please check them. Cities were matched by name. Wikipedia village articles may themselves derive from census
data, so the two sources are not proven independent, and neither is the governorate's own list.

## Count per centre (cities, villages, left out)

| Centre | Cities | Villages | Left out |
|---|---|---|---|
| Qena | 1 | 21 | 3 |
| Nag Hammadi | 1 | 24 | 4 |
| Dishna | 1 | 17 | 0 |
| Al Waqf | 1 | 2 | 1 |
| Farshut | 1 | 7 | 2 |
| Abu Tesht | 1 | 31 | 2 |
| Qift | 1 | 8 | 0 |
| Qus | 1 | 24 | 0 |
| Naqada | 1 | 6 | 0 |

## Left out, for the product owner

In source 1 but not confirmed by source 2:

- Qena: الدير الغربي، الدير الشرقي (the article found is about a village of the same name in Esna)، الكلاحين أبنود
- Nag Hammadi: السلامية، السماينة، الغربي بالسلامية، عزبة بوصة (marefa.org lists a similar name under Abu Tesht)
- Al Waqf: القلمينا
- Farshut: القببيه (marefa.org spells it القبيبه)، كوم البيجا
- Abu Tesht: الحسينات، الزرايب

Also not loaded: the five city quarters (شياخات) of قسم قنا, New Qena City, and villages or hamlets (نجوع) that
source 1 does not list. An admin can add any of them.

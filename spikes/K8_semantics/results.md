| id | type | formula | base1 | ci0 | nd1 | ond1 | todate | enus |
|---|---|---|---|---|---|---|---|---|
| r01 | string | `ToText(Round(2.5), 6)` | `3,000000` | = | = | = | = | = |
| r02 | string | `ToText(Round(3.5), 6)` | `4,000000` | = | = | = | = | = |
| r03 | string | `ToText(Round(-2.5), 6)` | `-3,000000` | = | = | = | = | = |
| r04 | string | `ToText(Round({T.n3}), 6)` | `-3,000000` | = | = | = | = | `-3.000000` |
| r05 | string | `ToText(Round(1.005, 2), 6)` | `1,010000` | = | = | = | = | = |
| r06 | string | `ToText(Round({T.n4}, 2), 6)` | `1,010000` | = | = | = | = | `1.010000` |
| r07 | string | `ToText(Round(2.675, 2), 6)` | `2,680000` | = | = | = | = | = |
| r08 | string | `ToText(Round({T.n5}, 2), 6)` | `2,680000` | = | = | = | = | `2.680000` |
| r09 | string | `ToText(Round(0.125, 2), 6)` | `0,130000` | = | = | = | = | = |
| r10 | string | `ToText(Round(-0.125, 2), 6)` | `-0,130000` | = | = | = | = | = |
| r11 | string | `ToText(Round(1234.5678, -2), 6)` | `1.200,000000` | = | = | = | = | = |
| r12 | string | `ToText(Round({T.c3}, 2), 6)` | `2,680000` | = | = | = | = | `2.680000` |
| r13 | string | `ToText(Round(0.5), 6)` | `1,000000` | = | = | = | = | = |
| r14 | string | `ToText(Round(1.115, 2), 6)` | `1,120000` | = | = | = | = | = |
| r15 | string | `ToText(Round(0.285, 2), 6)` | `0,290000` | = | = | = | = | = |
| r16 | string | `ToText(Truncate(2.7), 6)` | `2,000000` | = | = | = | = | = |
| r17 | string | `ToText(Truncate(-2.7), 6)` | `-2,000000` | = | = | = | = | = |
| r18 | string | `ToText(Truncate(1.239, 2), 6)` | `1,230000` | = | = | = | = | = |
| r19 | string | `ToText(Truncate(-1.239, 2), 6)` | `-1,230000` | = | = | = | = | = |
| r20 | string | `ToText(Abs(-3.25), 6)` | `3,250000` | = | = | = | = | = |
| r21 | string | `ToText(Remainder(7, 3), 6)` | `1,000000` | = | = | = | = | = |
| r22 | string | `ToText(Remainder(-7, 3), 6)` | `-1,000000` | = | = | = | = | = |
| r23 | string | `ToText(Remainder(7, -3), 6)` | `1,000000` | = | = | = | = | = |
| r24 | string | `ToText(Remainder(7.5, 2), 6)` | `1,500000` | = | = | = | = | = |
| r25 | string | `ToText(7 \ 2, 6)` | `3,000000` | = | = | = | = | = |
| r26 | string | `ToText(-7 \ 2, 6)` | `-3,000000` | = | = | = | = | = |
| r27 | string | `ToText(7.9 \ 2, 6)` | `4,000000` | = | = | = | = | = |
| r28 | string | `ToText(7 mod 3, 6)` | `1,000000` | = | = | = | = | = |
| r29 | string | `ToText(-7 mod 3, 6)` | `-1,000000` | = | = | = | = | = |
| r30 | string | `ToText(7 / 2, 6)` | `3,500000` | = | = | = | = | = |
| r31 | string | `ToText(1 / 3, 15)` | `#RUNTIME: Die Anzahl der Dezimalstellen ist zu groß oder keine ganze Zahl.` | = | = | = | = | `#RUNTIME: The number of decimal places is too large or not an integer.` |
| r32 | string | `ToText(0.1 + 0.2, 17)` | `#RUNTIME: Die Anzahl der Dezimalstellen ist zu groß oder keine ganze Zahl.` | = | = | = | = | `#RUNTIME: The number of decimal places is too large or not an integer.` |
| r33 | string | `ToText(2 ^ 10, 0)` | `1.024` | = | = | = | = | = |
| r34 | string | `ToText({T.c1} * 3, 6)` | `3.703,500000` | = | = | = | = | `3,703.500000` |
| r35 | string | `ToText({T.c1} / 7, 10)` | `176,3571428571` | = | = | = | = | `176.3571428571` |
| r36 | string | `ToText(Round({T.c1} / 7, 2), 6)` | `176,360000` | = | = | = | = | `176.360000` |
| r37 | string | `ToText(Remainder(7, 0), 6)` | `#RUNTIME: Division durch Null.` | = | = | = | = | `#RUNTIME: Division by zero.` |
| r38 | string | `ToText(7 / 0, 2)` | `#RUNTIME: Division durch Null.` | = | = | = | = | `#RUNTIME: Division by zero.` |
| r39 | string | `ToText(7 \ 0, 2)` | `#RUNTIME: Division durch Null.` | = | = | = | = | `#RUNTIME: Division by zero.` |
| r40 | string | `ToText(Round(2.5, 0), 6)` | `3,000000` | = | = | = | = | = |
| r41 | string | `ToText(Round(-0.5), 6)` | `-1,000000` | = | = | = | = | = |
| r42 | string | `ToText({T.i2} \ 2, 6)` | `-3,000000` | = | = | = | = | `-3.000000` |
| r43 | string | `ToText(Remainder({T.i2}, 2), 6)` | `-1,000000` | = | = | = | = | `-1.000000` |
| d01 | string | `ToText(1.005)` | `1,01` | = | = | = | = | = |
| d02 | string | `ToText({T.n4})` | `1,01` | = | = | = | = | `1.01` |
| d03 | string | `ToText(2.675)` | `2,68` | = | = | = | = | = |
| d04 | string | `ToText({T.n5})` | `2,68` | = | = | = | = | `2.68` |
| d05 | string | `ToText(1.115, 2)` | `1,12` | = | = | = | = | = |
| d06 | string | `ToText(0.285, 2)` | `0,29` | = | = | = | = | = |
| d07 | string | `ToText(0.125, 2)` | `0,13` | = | = | = | = | = |
| d08 | string | `ToText(-0.125, 2)` | `-0,13` | = | = | = | = | = |
| d09 | string | `ToText(2.5, 0)` | `3` | = | = | = | = | = |
| d10 | string | `ToText(-2.5, 0)` | `-3` | = | = | = | = | = |
| d11 | string | `ToText(0.5, 0)` | `1` | = | = | = | = | = |
| d12 | string | `ToText(-0.004, 2)` | `0,00` | = | = | = | = | = |
| d13 | string | `ToText({T.n7}, 2)` | `0,00` | = | = | = | = | `0.00` |
| d14 | string | `ToText({T.c2}, 2)` | `0,00` | = | = | = | = | `0.00` |
| d15 | string | `ToText(-0.5, 0)` | `-1` | = | = | = | = | = |
| d16 | string | `ToText(1234567.891)` | `1.234.567,89` | = | = | = | = | = |
| d17 | string | `ToText({T.n8}, 0)` | `1.234.568` | = | = | = | = | `1,234,568` |
| d18 | string | `ToText(123456789012345.67, 2)` | `123.456.789.012.346,00` | = | = | = | = | = |
| d19 | string | `ToText(0.000049, 4)` | `0,0000` | = | = | = | = | = |
| d20 | string | `ToText(999.995, 2)` | `1.000,00` | = | = | = | = | = |
| d21 | string | `ToText({T.c3})` | `2,68` | = | = | = | = | `2.68` |
| d22 | string | `ToText({T.c3}, 2)` | `2,68` | = | = | = | = | `2.68` |
| d23 | string | `ToText(1e20, 0)` | `#RUNTIME: Eine ) fehlt.` | = | = | = | = | `#RUNTIME: The ) is missing.` |
| d24 | string | `ToText(-0.0001, 2)` | `0,00` | = | = | = | = | = |
| d25 | string | `ToText(2.345, 2)` | `2,35` | = | = | = | = | = |
| d26 | string | `ToText({T.n6}, 2)` | `0,13` | = | = | = | = | `0.13` |
| d27 | string | `ToText(1.5, 0)` | `2` | = | = | = | = | = |
| d28 | string | `ToText(0.045, 2)` | `0,05` | = | = | = | = | = |
| t01 | string | `ToText(1234.5)` | `1.234,50` | = | = | = | = | = |
| t02 | string | `ToText(1234.5, 0)` | `1.235` | = | = | = | = | = |
| t03 | string | `ToText(1234.5, 1)` | `1.234,5` | = | = | = | = | = |
| t04 | string | `ToText(1234.5, 3)` | `1.234,500` | = | = | = | = | = |
| t05 | string | `ToText(-1234.5)` | `-1.234,50` | = | = | = | = | = |
| t06 | string | `ToText(1234.5, 2, "")` | `1234,50` | = | = | = | = | = |
| t07 | string | `ToText(1234.5, 2, ".", ",")` | `1.234,50` | = | = | = | = | = |
| t08 | string | `ToText(1234.5, "#,##0.00")` | `1.234,50` | = | = | = | = | = |
| t09 | string | `ToText(1234.5, "0")` | `1234` | = | = | = | = | = |
| t10 | string | `ToText(0.5, "0.00")` | `0,50` | = | = | = | = | = |
| t11 | string | `ToText(-1234.5, "#,##0.00")` | `-1.234,50` | = | = | = | = | = |
| t12 | string | `ToText({T.c1})` | `1.234,50` | = | = | = | = | `1,234.50` |
| t13 | string | `ToText({T.c1}, 0)` | `1.235` | = | = | = | = | `1,235` |
| t14 | string | `ToText({T.i1})` | `42,00` | = | = | = | = | `42.00` |
| t15 | string | `ToText(42)` | `42,00` | = | = | = | = | = |
| t16 | string | `ToText(0)` | `0,00` | = | = | = | = | = |
| t17 | string | `ToText(-0)` | `0,00` | = | = | = | = | = |
| t18 | string | `ToText(true)` | `Wahr` | = | = | = | = | = |
| t19 | string | `ToText({T.b1})` | `Wahr` | = | = | = | = | `True` |
| t20 | string | `ToText({T.d1})` | `31.01.2026  00:00:00` | = | = | = | = | `1/31/2026  12:00:00AM` |
| t21 | string | `ToText({T.d2})` | `01.03.2026  13:05:09` | = | = | = | = | `3/1/2026   1:05:09PM` |
| t22 | string | `ToText(Date(2026, 1, 31))` | `31.01.2026` | = | = | = | = | = |
| t23 | string | `ToText(Date(2026, 1, 31), "dd.MM.yyyy")` | `31.01.2026` | = | = | = | = | = |
| t24 | string | `ToText(Date(2026, 1, 31), "d.M.yy")` | `31.1.26` | = | = | = | = | = |
| t25 | string | `ToText(Date(2026, 3, 1), "dd MMM yyyy")` | `01 Mrz 2026` | = | = | = | = | = |
| t26 | string | `ToText(Date(2026, 3, 1), "dddd, d. MMMM yyyy")` | `Sonntag,  1. März 2026` | = | = | = | = | = |
| t27 | string | `ToText({T.d2}, "dd.MM.yyyy HH:mm:ss")` | `01.03.2026 13:05:09` | = | = | = | = | = |
| t28 | string | `ToText({T.d2}, "hh:mm tt")` | `01:05 ` | = | = | = | = | `01:05 PM` |
| t29 | string | `ToText(DateTime(2026, 1, 31, 13, 5, 9))` | `31.01.2026  13:05:09` | = | = | = | = | = |
| t30 | string | `CStr(1234.5)` | `1.234,50` | = | = | = | = | = |
| t31 | string | `CStr(1234.5, 0)` | `1.235` | = | = | = | = | = |
| t32 | string | `CStr(1 / 3)` | `0,33` | = | = | = | = | = |
| t33 | string | `CStr({T.i1})` | `42,00` | = | = | = | = | `42.00` |
| t34 | string | `CStr(true)` | `Wahr` | = | = | = | = | = |
| t35 | string | `CStr({T.d1})` | `31.01.2026  00:00:00` | = | = | = | = | `1/31/2026  12:00:00AM` |
| t36 | string | `CStr(Date(2026, 1, 31))` | `31.01.2026` | = | = | = | = | = |
| t37 | string | `CStr({T.c1})` | `1.234,50` | = | = | = | = | `1,234.50` |
| t38 | string | `ToText(1234.5, 2, ".")` | `1.234,50` | = | = | = | = | = |
| t39 | string | `ToText(12, 0, "")` | `12` | = | = | = | = | = |
| t40 | string | `ToText(1.5e-7, 10)` | `#RUNTIME: Eine ) fehlt.` | = | = | = | = | `#RUNTIME: The ) is missing.` |
| t41 | string | `ToText({T.b2})` | `Falsch` | = | = | = | = | `False` |
| t42 | string | `ToText(1234567.891, 2)` | `1.234.567,89` | = | = | = | = | = |
| t43 | string | `ToText(-1234.5, 0)` | `-1.235` | = | = | = | = | = |
| t44 | string | `CStr(-0.004, 2)` | `0,00` | = | = | = | = | = |
| t45 | string | `ToText({T.i2})` | `-7,00` | = | = | = | = | `-7.00` |
| t46 | string | `ToText(1234.5, "#,##0.00;(#,##0.00)")` | `#RUNTIME: Fehlerhafte Zeichenfolge für Zahlenformat.` | = | = | = | = | `#RUNTIME: Bad number format string.` |
| t47 | string | `ToText(-1234.5, "#,##0.00;(#,##0.00)")` | `#RUNTIME: Fehlerhafte Zeichenfolge für Zahlenformat.` | = | = | = | = | `#RUNTIME: Bad number format string.` |
| n01 | string | `"[" + {T.s1} + "]"` | `` | = | `[]` | = | = | = |
| n02 | boolean | `IsNull({T.s1})` | `Wahr` | = | `Falsch` | = | = | `True` |
| n03 | boolean | `IsNull({T.nn})` | `Wahr` | = | `Falsch` | = | = | `True` |
| n04 | number | `{T.nn} + 1` | `` | = | `1,00` | `0,00` | = | = |
| n05 | string | `ToText({T.nn} + 1, 2)` | `` | = | `1,00` | = | = | = |
| n06 | boolean | `IsNull({T.nn} + 1)` | `#RUNTIME: Hier ist ein Feld erforderlich.` | = | = | = | = | `#RUNTIME: A field is required here.` |
| n07 | number | `Len({T.s1})` | `` | = | `0,00` | `0,00` | = | = |
| n08 | string | `"[" + Trim({T.s1}) + "]"` | `` | = | `[]` | = | = | = |
| n09 | boolean | `{T.s1} = ""` | `` | = | `Wahr` | `Falsch` | = | = |
| n10 | boolean | `{T.nn} = 0` | `` | = | `Wahr` | `Falsch` | = | = |
| n11 | string | `if IsNull({T.s1}) then "null" else "notnull"` | `null` | = | `notnull` | = | = | = |
| n12 | string | `if {T.s1} = "" then "empty" else "nonempty"` | `` | = | `empty` | = | = | = |
| n13 | string | `if {T.nn} > 0 then "pos" else "notpos"` | `` | = | `notpos` | = | = | = |
| n14 | string | `ToText({T.dn})` | `` | = | = | = | = | = |
| n15 | boolean | `IsNull({T.dn})` | `Wahr` | = | `Falsch` | = | = | `True` |
| n16 | string | `{T.s2} + {T.s1}` | `` | = | `abc` | = | = | = |
| n17 | number | `Len({T.s7})` | `0,00` | = | = | = | = | `0.00` |
| n18 | boolean | `IsNull({T.s7})` | `Falsch` | = | = | = | = | `False` |
| n19 | boolean | `IsNull({T.bn})` | `Wahr` | = | `Falsch` | = | = | `True` |
| n20 | string | `ToText({T.bn})` | `` | = | `Falsch` | = | = | = |
| n21 | string | `if {T.bn} then "t" else "f"` | `` | = | `f` | = | = | = |
| n22 | number | `{T.cn} * 2` | `` | = | `0,00` | `0,00` | = | = |
| n23 | boolean | `IsNull({T.cn})` | `Wahr` | = | `Falsch` | = | = | `True` |
| n24 | boolean | `not IsNull({T.s1}) and {T.s1} = "x"` | `Falsch` | = | = | = | = | `False` |
| n25 | string | `if IsNull({T.s1}) or {T.s1} = "" then "a" else "b"` | `a` | = | = | = | = | = |
| n26 | boolean | `{T.s1} = {T.s1}` | `` | = | `Wahr` | `Falsch` | = | = |
| n27 | string | `"[" & {T.s1} & "]"` | `` | = | `[]` | = | = | = |
| n28 | string | `if {T.s1} <> "x" then "ne" else "eq-or-null"` | `` | = | `ne` | = | = | = |
| n29 | string | `ToText({T.nn}, 2)` | `` | = | `0,00` | = | = | = |
| n30 | boolean | `IsNull(ToText({T.nn}, 2))` | `#RUNTIME: Hier ist ein Feld erforderlich.` | = | = | = | = | `#RUNTIME: A field is required here.` |
| s01 | boolean | `{T.s2} = "ABC"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s02 | boolean | `{T.s2} = "abc"` | `Wahr` | = | = | = | = | `True` |
| s03 | boolean | `{T.s2} < "ABD"` | `Wahr` | = | = | = | = | `True` |
| s04 | boolean | `"a" < "B"` | `Wahr` | = | = | = | = | `True` |
| s05 | boolean | `"B" < "a"` | `Falsch` | = | = | = | = | `False` |
| s06 | boolean | `{T.s3} = {T.s4}` | `Wahr` | = | = | = | = | `True` |
| s07 | boolean | `{T.s8} = {T.s9}` | `Wahr` | = | = | = | = | `True` |
| s08 | boolean | `"ä" < "b"` | `Wahr` | = | = | = | = | `True` |
| s09 | boolean | `"Ä" = "ä"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s10 | boolean | `{T.s6} = "MÜLLER"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s11 | boolean | `{T.s2} startswith "AB"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s12 | boolean | `{T.s2} startswith "ab"` | `Wahr` | = | = | = | = | `True` |
| s13 | boolean | `{T.s2} like "A*"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s14 | boolean | `{T.s2} like "a?c"` | `Wahr` | = | = | = | = | `True` |
| s15 | boolean | `"ABC" in ["abc", "x"]` | `Wahr` | `Falsch` | = | = | = | `True` |
| s16 | boolean | `{T.s2} in "xabcx"` | `Wahr` | = | = | = | = | `True` |
| s17 | boolean | `"b" in "a" to "c"` | `Wahr` | = | = | = | = | `True` |
| s18 | boolean | `"B" in "a" to "c"` | `Wahr` | = | = | = | = | `True` |
| s19 | number | `Len({T.s5})` | `5,00` | = | = | = | = | `5.00` |
| s20 | string | `"[" + Trim({T.s5}) + "]"` | `[pad]` | = | = | = | = | = |
| s21 | string | `"[" + TrimLeft({T.s5}) + "]"` | `[pad]` | = | = | = | = | = |
| s22 | string | `"[" + TrimRight({T.s5}) + "]"` | `[  pad]` | = | = | = | = | = |
| s23 | string | `Mid("Hallo Welt", 2, 3)` | `all` | = | = | = | = | = |
| s24 | string | `"[" + Mid("Hallo", 4, 10) + "]"` | `[lo]` | = | = | = | = | = |
| s25 | string | `"[" + Mid("Hallo", 7) + "]"` | `[]` | = | = | = | = | = |
| s26 | string | `"[" + Mid("Hallo", 2) + "]"` | `[allo]` | = | = | = | = | = |
| s27 | string | `"[" + Left("Hallo", 10) + "]"` | `[Hallo]` | = | = | = | = | = |
| s28 | string | `"[" + Right("Hallo", 2) + "]"` | `[lo]` | = | = | = | = | = |
| s29 | string | `"[" + Left("Hallo", 0) + "]"` | `[]` | = | = | = | = | = |
| s30 | string | `ReplicateString("ab", 3)` | `ababab` | = | = | = | = | = |
| s31 | string | `"[" + Space(3) + "]"` | `[   ]` | = | = | = | = | = |
| s32 | number | `Length("Hallo")` | `5,00` | = | = | = | = | `5.00` |
| s33 | string | `"a" & 1` | `a1,00` | = | = | = | = | = |
| s34 | string | `"a" + 1` | `#RUNTIME: Hier ist eine Zeichenfolge erforderlich.` | = | = | = | = | `#RUNTIME: A string is required here.` |
| s35 | string | `"a" & {T.nn}` | `` | = | `a0,00` | = | = | = |
| s36 | string | `"x" & 1.5` | `x1,50` | = | = | = | = | = |
| s37 | string | `"x" & Date(2026, 1, 31)` | `x31.01.2026` | = | = | = | = | = |
| s38 | string | `"x" & true` | `xWahr` | = | = | = | = | = |
| s40 | number | `Len({T.s3})` | `6,00` | = | = | = | = | `6.00` |
| s41 | number | `Len({T.s9})` | `2,00` | = | = | = | = | `2.00` |
| s42 | string | `"[" + Mid({T.s3}, 5, 1) + "]"` | `[ß]` | = | = | = | = | = |
| s43 | boolean | `"abc" = "abc "` | `Wahr` | = | = | = | = | `True` |
| s44 | boolean | `{T.s2} <> "ABC"` | `Falsch` | `Wahr` | = | = | = | `False` |
| s45 | boolean | `"Z" > "Ä"` | `Wahr` | = | = | = | = | `True` |
| s46 | boolean | `"10" < "9"` | `Wahr` | = | = | = | = | `True` |
| s47 | string | `if {T.s2} = "ABC" then "eq" else "ne"` | `eq` | `ne` | = | = | = | = |
| s48 | boolean | `"a" = "A"` | `Wahr` | `Falsch` | = | = | = | `True` |
| s49 | string | `"[" + Mid("Hallo", 0, 2) + "]"` | `#RUNTIME: Die Anfangsposition ist kleiner als 1 oder keine ganze Zahl.` | = | = | = | = | `#RUNTIME: Start position is less than 1 or not an integer.` |
| s50 | string | `"[" + Right("Hallo", 10) + "]"` | `[Hallo]` | = | = | = | = | = |
| s51 | boolean | `{T.s3} < {T.s4}` | `Falsch` | = | = | = | = | `False` |
| s52 | boolean | `{T.s2} in ["ABC"]` | `Wahr` | `Falsch` | = | = | = | `True` |
| s53 | boolean | `{T.s6} startswith "mü"` | `Wahr` | `Falsch` | = | = | = | `True` |
| c01 | number | `CDbl("1,5")` | `1,50` | = | = | = | = | `1.50` |
| c02 | number | `CDbl("1.5")` | `15,00` | = | = | = | = | `15.00` |
| c03 | number | `ToNumber("1.234,5")` | `1.234,50` | = | = | = | = | `#RUNTIME: The string is non-numeric.` |
| c04 | number | `ToNumber("1,234.5")` | `#RUNTIME: Zeichenfolge ist nicht numerisch.` | = | = | = | = | `1,234.50` |
| c05 | number | `Val("12abc")` | `12,00` | = | = | = | = | `12.00` |
| c06 | number | `Val("1,5")` | `1,00` | = | = | = | = | `1.00` |
| c07 | number | `Val("1.5")` | `1,50` | = | = | = | = | `1.50` |
| c08 | boolean | `IsDate("31.01.2026")` | `Wahr` | = | = | = | = | `True` |
| c09 | boolean | `IsDate("2026-01-31")` | `Wahr` | = | = | = | = | `True` |
| c10 | boolean | `IsDate("31.13.2026")` | `Falsch` | = | = | = | = | `False` |
| c11 | boolean | `IsDate("")` | `Falsch` | = | = | = | = | `False` |
| c12 | boolean | `IsDate("1/31/2026")` | `Wahr` | = | = | = | = | `True` |
| c13 | number | `CDbl({T.i1})` | `42,00` | = | = | = | = | `42.00` |
| c14 | number | `ToNumber("abc")` | `#RUNTIME: Zeichenfolge ist nicht numerisch.` | = | = | = | = | `#RUNTIME: The string is non-numeric.` |
| c15 | number | `Val("")` | `0,00` | = | = | = | = | `0.00` |
| c16 | string | `ToText(CDbl("1.234,5"), 2)` | `1.234,50` | = | = | = | = | `#RUNTIME: The string is non-numeric.` |
| c17 | boolean | `IsDate("31.01.26")` | `Wahr` | = | = | = | = | `True` |
| c18 | number | `Year({T.d1})` | `2.026,00` | = | = | = | = | `2,026.00` |
| c19 | number | `Month({T.d2})` | `3,00` | = | = | = | = | `3.00` |
| c20 | number | `Day({T.d2})` | `1,00` | = | = | = | = | `1.00` |
| c21 | number | `Year(Date(2024, 2, 29))` | `2.024,00` | = | = | = | = | `2,024.00` |
| c22 | string | `ToText(Val("  12,5x"), 4)` | `12,0000` | = | = | = | = | = |
| c23 | string | `ToText(ToNumber("12"), 4)` | `12,0000` | = | = | = | = | = |
| c24 | boolean | `IsDate("29.02.2025")` | `Falsch` | = | = | = | = | `False` |
| g01 | date | `Date(2026, 1, 31)` | `31.01.2026` | = | = | = | = | `1/31/2026` |
| g02 | date | `Date({T.d2})` | `01.03.2026` | = | = | = | = | `3/1/2026` |
| g03 | string | `ToText(Date(2026, 1, 31) + 1)` | `01.02.2026` | = | = | = | = | = |
| g04 | number | `Date(2026, 3, 1) - Date(2026, 1, 31)` | `29,00` | = | = | = | = | `29.00` |
| g05 | string | `ToText({T.d2} + 1)` | `02.03.2026  13:05:09` | = | = | = | = | `3/2/2026   1:05:09PM` |
| g06 | string | `ToText({T.d2} - {T.d1}, 6)` | `29,545243` | = | = | = | = | `29.545243` |
| g07 | boolean | `Date(2026, 1, 31) < Date(2026, 2, 1)` | `Wahr` | = | = | = | = | `True` |
| g08 | boolean | `{T.d1} = Date(2026, 1, 31)` | `Wahr` | = | = | = | = | `True` |
| g09 | number | `Year(Date(2026, 1, 31) + 365)` | `2.027,00` | = | = | = | = | `2,027.00` |
| g10 | date | `Date(2026, 2, 30)` | `#RUNTIME: Eine Tageszahl muss zwischen 1 und der Anzahl der Tage des Monats liegen.` | = | = | = | = | `#RUNTIME: A day number must be between 1 and the number of days in the month.` |
| g11 | date | `Date(2026, 13, 1)` | `#RUNTIME: Eine Monatszahl muss zwischen 1 und 12 liegen.` | = | = | = | = | `#RUNTIME: A month number must be between 1 and 12.` |
| g12 | string | `ToText(Date({T.d2}))` | `01.03.2026` | = | = | = | = | `3/1/2026` |
| g13 | number | `Month(Date(2026, 1, 31) + 1)` | `2,00` | = | = | = | = | `2.00` |
| g14 | boolean | `{T.d2} > {T.d1}` | `Wahr` | = | = | = | = | `True` |
| g15 | string | `ToText(Date(2026, 1, 31) - 31)` | `31.12.2025` | = | = | = | = | = |
| g16 | date | `{T.d1}` | `31.01.2026  00:00:00` | = | = | = | = | `1/31/2026  12:00:00AM` |
| g17 | datetime | `{T.d2}` | `01.03.2026  13:05:09` | = | = | = | = | `3/1/2026   1:05:09PM` |
| g18 | boolean | `Date(2026, 1, 31) in Date(2026, 1, 1) to Date(2026, 12, 31)` | `Wahr` | = | = | = | = | `True` |
| g19 | number | `Day(Date(2026, 1, 31) + 30)` | `2,00` | = | = | = | = | `2.00` |
| g20 | boolean | `{T.d2} = Date(2026, 3, 1)` | `Wahr` | = | = | = | = | `True` |
| g21 | string | `ToText(Date(2026, 1, 31) + 0.5)` | `#RUNTIME: Die Anzahl der Tage liegt außerhalb des zulässigen Bereichs.` | = | = | = | = | `#RUNTIME: The number of days is out of range.` |
| i01 | string | `if 5 in 1 to 10 then "y" else "n"` | `y` | = | = | = | = | = |
| i02 | boolean | `10 in 1 to 10` | `Wahr` | = | = | = | = | `True` |
| i03 | boolean | `10 in 1 to_ 10` | `Falsch` | = | = | = | = | `False` |
| i04 | boolean | `5 in [1, 5, 7]` | `Wahr` | = | = | = | = | `True` |
| i05 | string | `Select 3 Case 1: "a" Case 2 to 4: "b" Default: "c"` | `b` | = | = | = | = | = |
| i06 | string | `IIf(1 > 2, "a", "b")` | `b` | = | = | = | = | = |
| i07 | number | `if false then 1` | `0,00` | = | = | = | = | `0.00` |
| i08 | string | `"[" + (if false then "a") + "]"` | `[]` | = | = | = | = | = |
| i09 | boolean | `not (1 = 2)` | `Wahr` | = | = | = | = | `True` |
| i10 | boolean | `true and false or true` | `Wahr` | = | = | = | = | `True` |
| i11 | boolean | `1 = 1.0` | `Wahr` | = | = | = | = | `True` |
| i12 | number | `if {T.b1} then 1 else 2` | `1,00` | = | = | = | = | `1.00` |
| i13 | string | `ToText(if {T.n1} > 5 then {T.n1} else {T.n2}, 2)` | `7,00` | = | = | = | = | `7.00` |
| i14 | number | `1 + 2 * 3 ^ 2` | `19,00` | = | = | = | = | `19.00` |
| i15 | number | `-2 ^ 2` | `-4,00` | = | = | = | = | `-4.00` |
| i16 | number | `1; 2; 3` | `3,00` | = | = | = | = | `3.00` |
| i18 | number | `Abs({T.n3})` | `2,50` | = | = | = | = | `2.50` |
| i19 | boolean | `{T.n1} in [7, 8]` | `Wahr` | = | = | = | = | `True` |
| i20 | boolean | `2.5 in 1 to 2.5` | `Wahr` | = | = | = | = | `True` |
| i21 | boolean | `false and (1 / 0 = 1)` | `Falsch` | = | = | = | = | `False` |
| i22 | boolean | `true or (1 / 0 = 1)` | `Wahr` | = | = | = | = | `True` |
| i23 | string | `if {T.n1} = 7 then "a" else if {T.n1} = 8 then "b" else "c"` | `a` | = | = | = | = | = |
| i24 | date | `if false then Date(2026, 1, 1)` | `` | = | = | = | = | = |
| i25 | string | `"[" + ToText(if false then Date(2026, 1, 1)) + "]"` | `[]` | = | = | = | = | = |
| v01 | number | `1234567.891` | `1.234.567,89` | = | = | = | = | `1,234,567.89` |
| v02 | number | `-0.004` | `0,00` | = | = | = | = | `0.00` |
| v03 | number | `1.005` | `1,01` | = | = | = | = | `1.01` |
| v04 | number | `2.675` | `2,68` | = | = | = | = | `2.68` |
| v05 | number | `0.125` | `0,13` | = | = | = | = | `0.13` |
| v06 | currency | `CCur(1234.5)` | `1.234,50 €` | = | = | = | = | `€1,234.50` |
| v07 | currency | `{T.c2}` | `0,00` | = | = | = | = | `0.00` |
| v08 | number | `{T.i1}` | `42,00` | = | = | = | = | `42.00` |
| v09 | boolean | `true` | `Wahr` | = | = | = | = | `True` |
| v10 | date | `Date(2026, 3, 1)` | `01.03.2026` | = | = | = | = | `3/1/2026` |
| v11 | datetime | `DateTime(2026, 3, 1, 13, 5, 9)` | `01.03.2026  13:05:09` | = | = | = | = | `3/1/2026   1:05:09PM` |
| v12 | number | `-1234.5` | `-1.234,50` | = | = | = | = | `-1,234.50` |
| v13 | number | `0` | `0,00` | = | = | = | = | `0.00` |
| v14 | number | `1e15` | `#RUNTIME: Der übrige Text scheint nicht zur Formel zu gehören.` | = | = | = | = | `#RUNTIME: The remaining text does not appear to be part of the formula.` |
| v15 | number | `1 / 3` | `0,33` | = | = | = | = | `0.33` |
| f01 | field:n1 | `-` | `7,00` | = | = | = | = | `7.00` |
| f02 | field:n3 | `-` | `-2,50` | = | = | = | = | `-2.50` |
| f03 | field:n4 | `-` | `1,01` | = | = | = | = | `1.01` |
| f04 | field:n5 | `-` | `2,68` | = | = | = | = | `2.68` |
| f05 | field:n6 | `-` | `0,13` | = | = | = | = | `0.13` |
| f06 | field:n7 | `-` | `0,00` | = | = | = | = | `0.00` |
| f07 | field:n8 | `-` | `1.234.567,89` | = | = | = | = | `1,234,567.89` |
| f08 | field:nz | `-` | `0,00` | = | = | = | = | `0.00` |
| f09 | field:nn | `-` | `` | = | `0,00` | = | = | = |
| f10 | field:c1 | `-` | `1.234,50` | = | = | = | = | `1,234.50` |
| f11 | field:c2 | `-` | `0,00` | = | = | = | = | `0.00` |
| f12 | field:c3 | `-` | `2,68` | = | = | = | = | `2.68` |
| f13 | field:i1 | `-` | `42` | = | = | = | = | = |
| f14 | field:i2 | `-` | `-7` | = | = | = | = | = |
| f15 | field:d1 | `-` | `31.01.2026  00:00:00` | = | = | = | = | `1/31/2026  12:00:00AM` |
| f16 | field:d2 | `-` | `01.03.2026  13:05:09` | = | = | = | = | `3/1/2026   1:05:09PM` |
| f17 | field:b1 | `-` | `Wahr` | = | = | = | = | `True` |
| f18 | field:b2 | `-` | `Falsch` | = | = | = | = | `False` |
| f19 | field:s2 | `-` | `abc` | = | = | = | = | = |
| f20 | field:s1 | `-` | `` | = | = | = | = | = |
| f21 | field:s9 | `-` | `é` | = | = | = | = | = |
| f22 | field:dn | `-` | `` | = | = | = | = | = |
| t48 | string | `ToText(1235.5, "0")` | `1235` | = | = | = | = | = |
| t49 | string | `ToText(1234.6, "0")` | `1234` | = | = | = | = | = |
| t50 | string | `ToText(0.125, "0.00")` | `0,13` | = | = | = | = | = |
| t51 | string | `ToText(-1234.5, "0")` | `-1234` | = | = | = | = | = |
| t52 | string | `ToText(2.675, "0.00")` | `2,68` | = | = | = | = | = |
| t53 | string | `ToText(Date(2026, 3, 1), "d.M.yyyy")` | ` 1.3.2026` | = | = | = | = | = |
| t54 | string | `ToText(Date(2026, 3, 1), "dd.MM.yy")` | `01.03.26` | = | = | = | = | = |
| t55 | string | `ToText(Date(2026, 3, 1), "ddd")` | `So` | = | = | = | = | = |
| t56 | string | `ToText(1234.5, "#,##0")` | `1.234` | = | = | = | = | = |
| t57 | string | `ToText(0.5, "#")` | `0` | = | = | = | = | = |
| t58 | string | `ToText(1234.5, "0.0")` | `1234,5` | = | = | = | = | = |
| t59 | string | `ToText(1234.25, "0.0")` | `1234,2` | = | = | = | = | = |
| t60 | string | `ToText(1234.35, "0.0")` | `1234,3` | = | = | = | = | = |
| n31 | string | `if IsNull({T.s1}) then "" else {T.s1}` | `` | = | = | = | = | = |
| n32 | number | `if IsNull({T.nn}) then 0 else {T.nn}` | `0,00` | = | = | = | = | `0.00` |
| n33 | string | `ToText(if IsNull({T.nn}) then 0 else {T.nn}, 2)` | `0,00` | = | = | = | = | `0.00` |
| n34 | boolean | `{T.nn} > 0 or true` | `` | = | `Wahr` | `Falsch` | = | = |
| n35 | boolean | `true or {T.nn} > 0` | `Wahr` | = | = | = | = | `True` |
| s54 | boolean | `{T.s2} = "abc  "` | `Wahr` | = | = | = | = | `True` |
| s55 | boolean | `"" = " "` | `Wahr` | = | = | = | = | `True` |
| s56 | number | `Len("abc  ")` | `5,00` | = | = | = | = | `5.00` |
| t61 | string | `ToText(1234.9, "0")` | `1234` | = | = | = | = | = |
| t62 | string | `ToText(7.5, "0")` | `7` | = | = | = | = | = |
| t63 | string | `ToText(0.126, "0.00")` | `0,13` | = | = | = | = | = |
| t64 | string | `ToText(0.124, "0.00")` | `0,12` | = | = | = | = | = |
| t65 | string | `ToText(1234.26, "0.0")` | `1234,2` | = | = | = | = | = |
| t66 | string | `ToText(12.7, "000000")` | `000012` | = | = | = | = | = |
| t67 | string | `ToText(1234.5, 0, "")` | `1235` | = | = | = | = | = |
| t68 | string | `ToText(-0.5, "0")` | `-0` | = | = | = | = | = |
| t69 | string | `ToText(Date(2026, 3, 1), "ddMMyy")` | `010326` | = | = | = | = | = |
| t70 | string | `ToText(0.375, "0.00")` | `0,38` | = | = | = | = | = |

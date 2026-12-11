using System;
using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>
    /// The 50 rows of "Level Progression (Levels 1–50)" transcribed into code. Each row keeps the sheet's numbers
    /// (ramps, models per ramp, goal, colors, covered count) and its start layout in the compact notation documented
    /// on <see cref="LevelSpec.ParseLayout"/>. Edit a row here and re-run "Runway Sort ▸ Bake Levels" to change a level.
    ///
    /// Color letters: R Red, O Orange, Y Yellow, G Green, C Light Blue, B Blue, P Purple, L Lavender, K Pink.
    /// </summary>
    public static class LevelSpecTable
    {
        public const int LevelCount = 100;

        const LevelDifficulty N = LevelDifficulty.Normal;
        const LevelDifficulty H = LevelDifficulty.Hard;
        const LevelDifficulty S = LevelDifficulty.SuperHard;
        const string All9 = "ROYGCBPLK";

        static LevelSpec[] _all;

        public static LevelSpec[] All
        {
            get { return _all ?? (_all = Build()); }
        }

        public static LevelSpec Get(int level)
        {
            return All[level - 1];
        }

        static LevelSpec[] Build()
        {
            var list = new List<LevelSpec>(LevelCount);

            // Layout tokens: a color letter per model (door end first), "?" a covered model, "-" an empty ramp,
            // "#R"/"#2" a lock, "[R]" the ramp's door color. Elsewhere the generator chooses door colors.
            //        lvl diff ramps cap goal colors      covered  layout (door -> end of line)
            // Levels 1–30 follow the reference Magic Sort's first 30 levels (video "Magic Sort Level 1–100"):
            // its tubes become ramps (7 at most on screen; the rest roll in), its colors become the goal, its empty
            // tubes become empty ramps, its hidden layers become covered models and its wrapped bottles become VIP
            // locks. Lines hold 4 models from level 4, as its tubes hold 4 layers. Our doors need at least as many
            // collections as ramps (less one when nothing rolls in, as on level 1), so small reference levels repeat a color
            // or two to make up the goal.
            //        lvl diff ramps cap goal colors covered  [empties  locks]  note
            Add(list, 1, N, 2, 3, 1, "R", 0, "R | [R] R R", "Tutorial: one color; drag the red model onto the red line (reference level 1)");
            list[list.Count - 1].tutorial = "0/0>1";
            list[list.Count - 1].tutorialTips = new[] { "Drag the red model onto the red line.\nA full line walks out through the door of its color!" };
            // Red line, white ramp (red, yellow on top), yellow line: only matching colors line up.
            Add(list, 2, N, 3, 2, 2, "RY", 0, "[R] R | R Y | [Y] Y", "Tutorial: only the same color lines up (reference level 2)");
            list[list.Count - 1].tutorial = "1/1>2 1/0>0";
            list[list.Count - 1].tutorialTips = new[]
            {
                "Only the same color can join a line.\nDrag the yellow model onto the yellow line!",
                "Now the red model onto the red line!"
            };
            // Reference level 3: bottles yellow-over-red, red-over-blue, blue-over-yellow and an empty one. Here the
            // top of a bottle is the end of the line, the doors are red, yellow, blue, and the empty ramp is white.
            Add(list, 3, N, 4, 2, 3, "RYB", 0, "[R] R Y | [Y] B R | [B] Y B | -", "Tutorial: a line only leaves through its own color's door (reference level 3)");
            list[list.Count - 1].tutorial = "0/1>3 1/1>0 1/1>0 1/0>2 0/0>1 1/0>0";
            list[list.Count - 1].tutorialTips = new[]
            {
                "A line walks out only through the door of its own color.\nPark the yellow model on the empty white ramp.",
                "Now the red model can join the red line!",
                "Put the two blues together.",
                "Park this yellow with the other yellow.",
                "Take the blues home to the blue door!",
                "And the yellows to the yellow door!"
            };
            // Reference level 4, colors listed from each door: red-yellow-blue-yellow, red-red-blue-blue,
            // yellow-blue-yellow-red, and two empty bottles. Three colors, three colored doors (red, yellow, blue);
            // the two empty bottles are two white ramps.
            Add(list, 4, N, 5, 4, 3, "RYB", 0, "[R] R Y B Y | [Y] R R B B | [B] Y B Y R | [W] - | [W] -", "Lines grow to 4, two white parking ramps (reference level 4)");
            list[list.Count - 1].tutorial = "0/3>3";
            list[list.Count - 1].tutorialTips = new[] { "Lines now hold 4, and there are two white ramps to park on.\nPark the yellow on a white ramp to start sorting." };
            // Levels 5–10 copy the reference screenshots exactly: each ramp lists its bottle from the bottom (door end)
            // to the top (end of line); colored bottles get the doors red, yellow, blue, green, purple, orange, pink in
            // order; empty bottles are white ramps ("[W]"). Our board is one row of at most six ramps, so the white
            // ramps stay on it and the colored bottles that do not fit roll in later, in screenshot order.
            Add(list, 5, N, 6, 4, 4, "RYBG", 0, "[R] R Y B R | [Y] R B R B | [B] G B G Y | [G] G G Y Y | [W] - | [W] -", "Extra Ramp introduced (reference level 5)");
            Add(list, 6, N, 6, 4, 5, "RYBGP", 0, "[R] R Y B Y | [Y] R B R R | [B] B Y G B | [G] P Y G G | [W] - | [W] -", "First real puzzle: five colors (reference level 6)");
            Queue(list, "[P] G P P P");
            // Eased 2026-12-02 (live data: 32% quit here, half of all games jammed before the first collection): R<->P and G<->Y swapped.
            Add(list, 7, N, 6, 4, 6, "RYBGPO", 6, "[R] R P Y B | [Y] Y Y Y B | [B] G G O R | [G] O P B G | [W] - | [W] -", "Covered models introduced (reference level 7)");
            Queue(list, "[P] ? ? ? P | [O] ? ? ? P");
            Add(list, 8, N, 6, 4, 6, "RYBGPO", 12, "[R] ? ? ? R | [Y] ? ? ? B | [B] ? ? ? P | [G] ? ? ? Y | [W] - | [W] -", "Covered-heavy (reference level 8)");
            Queue(list, "[P] Y Y G G | [O] O O O B");
            Add(list, 9, N, 6, 4, 6, "RYBGPO", 12, "[R] R ? ? Y | [Y] G ? ? G | [B] Y ? ? O | [G] B ? ? R | [W] - | [W] -", "Reference level 9");
            Queue(list, "[P] P ? ? O | [O] P ? ? G");
            // Level 10 (nine bottles): a level only moves on through collections, so the board must hold a color it can
            // finish. Bottles 3–6 and both empty bottles start on the board (pink can be finished from bottles 3 and 5);
            // bottles 1, 2 and 7 roll in, in screenshot order. Doors follow the plan the generator proves.
            Add(list, 10, N, 6, 4, 7, "RYBKGPO", 3, "Y K K K | O P G O | K P G B | ? ? ? G | [W] - | [W] -", "Onboarding peak: biggest board so far (reference level 10)");
            Queue(list, "R Y R Y | B G P O | ? ? ? B");
            for (int i = 0; i < list.Count; i++) list[i].exact = true; // levels 1–10 are copied from the reference
            Ref(list, 11, N, "RBYOPGK", "R Y B R | G P P O | ? ? ? Y | ? ? ? G | ? ? ? K | Y B G O | P O B K | [W] - | [W] - | [W] -", "Reference level 11 (10 bottles)");
            Ref(list, 12, N, "GBYROPKL", "R Y B G | P P G O | K R B O | R R O B | O L K Y | ? ? ? P | ? ? ? L | ? ? ? B | [W] - | [W] -", "Reference level 12 (10 bottles)");
            Ref(list, 13, N, "ROBPGKLY", "R ? ? R | B ? ? O | P ? ? O | G ? ? P | K ? ? O | L G B G | Y L L Y | R K O P | [W] - | [W] -", "Reference level 13 (10 bottles)");
            Ref(list, 14, H, "GYRPLKBO", "? ? ? G | ? ? ? Y | ? ? ? R | ? ? ? P | ? ? ? Y | K L P G | L K Y B | O O G B | [W] - | [W] -", "Reference level 14 (10 bottles)");
            Ref(list, 15, N, "BPGYORK", "? ? ? B | G G G P | O P G Y | K R O B | ? ? ? Y | ? ? ? O | [W] - | [W] - | ? ? ? P", "Reference level 15 (9 bottles)");
            Ref(list, 16, N, "RGOBYPLK", "? ? ? R | ? ? G | ? ? ? O | L P Y B | O O G K | ? ? ? K | ? ? P | ? ? ? L | Y Y | [W] -", "Reference level 16 (10 bottles)");
            Ref(list, 17, N, "YRLKOGBP", "? ? ? Y | ? ? R R | ? O K L | ? ? G R | ? ? ? G | ? ? ? L | ? ? O B | ? L L P | [W] - | [W] -", "Reference level 17 (10 bottles)");
            Ref(list, 18, N, "GRBKPOLYC", "R ? ? G | B ? ? R | P ? ? K | L ? ? O | C ? ? Y | L ? ? P | Y K K G | G C L C | O L R K | [W] - | [W] -", "Reference level 18 (11 bottles)");
            Ref(list, 19, S, "BGOLCPKRY", "? ? B | ? ? G | ? ? O | ? ? L | ? ? C | ? ? P | ? ? K | ? ? O | ? ? B | ? ? L | ? ? B | ? ? C", "Reference level 19 (12 bottles)");
            Ref(list, 20, N, "YRBOG", "R R Y Y | B B Y Y | [W] - | #Y ? ? ? ? | #B ? ? ? ? | #B ? ? ? ?", "Reference level 20 (6 bottles)");
            Ref(list, 21, N, "PORYGC", "#P ? ? ? ? | #P ? ? ? ? | #O ? ? ? ? | #O ? ? ? ? | O O R P | O R P O | [W] - | [W] -", "Reference level 21 (8 bottles)");
            Ref(list, 22, N, "BRYOPG", "R Y R B | Y G P O | R P O B | O Y B P | O R G G | #R ? ? ? ? | [W] - | [W] -", "Reference level 22 (8 bottles)");
            Ref(list, 23, N, "YRGBOCPL", "R Y Y Y | B B G R | Y B G R | #Y ? ? ? ? | #R ? ? ? ? | #B ? ? ? ? | #Y ? ? ? ? | #R ? ? ? ? | [W] - | [W] -", "Reference level 23 (10 bottles)");
            Ref(list, 24, H, "ORGPBLKY", "#O ? ? ? ? | P G R O | [W] - | K L O B | #L ? ? ? ? | #O ? ? ? ? | L L R O | [W] - | Y B L O | #O ? ? ? ?", "Reference level 24 (10 bottles)");
            Ref(list, 25, N, "LKGORYCB", "#L ? ? ? ? | #L ? ? ? ? | #L ? ? ? ? | #L ? ? ? ? | #L ? ? ? ? | L K L K | L G K G | L O O O | [W] - | [W] -", "Reference level 25 (10 bottles)");
            Ref(list, 26, N, "YRBKOPGLC", "R R Y Y | R R Y B | G P O K | O L P K | B B B Y | P K K O | #Y ? ? ? ? | #B ? ? ? ? | #R ? ? ? ? | [W] - | [W] -", "Reference level 26 (11 bottles)");
            Ref(list, 27, N, "LBKRGOYP", "#L ? ? ? ? | #L ? ? ? ? | [W] - | #L ? ? ? ? | #B ? ? ? ? | R K L L | R K G B | [W] - | O L B B | P G Y L", "Reference level 27 (10 bottles)");
            Ref(list, 28, N, "KLYORGCB", "#K ? ? ? ? | #L ? ? ? ? | #Y ? ? ? ? | K K L K | [W] - | #O ? ? ? ? | #K ? ? ? ? | #K ? ? ? ? | O O L K | [W] -", "Reference level 28 (10 bottles)");
            Ref(list, 29, S, "CLKBROYGP", "#C ? ? ? ? | #L ? ? ? ? | #K ? ? ? ? | K ? ? C | C ? ? C | K ? ? L | #C ? ? ? ? | #L ? ? ? ? | B ? ? L | [W] - | [W] -", "Reference level 29 (11 bottles)");
            Ref(list, 30, N, "BRYKPGOLC", "R ? ? B | B ? ? Y | P ? ? K | G ? ? Y | O ? ? O | O ? ? B | K ? ? L | L ? ? P | G ? ? R | [W] -", "Reference level 30 (10 bottles)");
            Ref(list, 31, N, "KLYOBGPR", "#K ? ? ? ? | ? Y ? L | #L ? ? ? ? | ? B ? O | #B ? ? ? ? | ? G ? K | ? P ? K | ? K ? K | [W] - | [W] -", "Reference level 31 (10 bottles)");
            Ref(list, 32, N, "KPOLYBRG", "O O P K | ? ? ? L | ? ? ? K | ? ? ? P | P B Y K | #K ? ? ? ? | #K ? ? ? ? | #L ? ? ? ? | [W] - | [W] -", "Reference level 32 (10 bottles)");
            Ref(list, 33, N, "BKPYCOLRG", "? ? ? B | ? ? ? K | ? ? ? P | ? ? ? Y | ? ? ? K | ? ? ? C | L L O Y | Y R P K | R G C L | [W] - | [W] -", "Reference level 33 (11 bottles)");
            // Eased 2026-11-18 (players needed 5-10 tries). The original, kept to restore later:
            // Ref(list, 34, H, "RCPGOYBLK", "C ? ? R | G ? ? P | #P ? ? ? ? | #O ? ? ? ? | G ? ? P | P ? ? O | [W] - | #G ? ? ? ? | #O ? ? ? ? | #P ? ? ? ? | [W] -", "Reference level 34 (11 bottles)");
            // Change: the Green rope is gone (Orange's door no longer waits on Green, so the Orange chain is one step)
            // and every "?" outside a rope is shown. Target about 20% bot wins.
            Ref(list, 34, H, "RCPGOYBLK", "C ? ? R | G ? ? P | #P ? ? ? ? | #O ? ? ? ? | G ? ? P | P ? ? O | [W] - | ? ? ? ? | #O ? ? ? ? | #P ? ? ? ? | [W] -", "Reference level 34 (11 bottles, eased)");
            Ease(list, 20, 30, 100);
            list[list.Count - 1].playtestGames = 0; // keep the board play-tested and approved on 2026-11-18
            Ref(list, 35, N, "YLCRBKPGO", "? C L Y | ? ? B R | ? ? ? K | ? ? ? K | ? ? C P | ? G B G | ? P Y O | ? ? O L | ? ? ? R | [W] - | [W] -", "Reference level 35 (11 bottles)");
            Ref(list, 36, N, "PGYLKBROC", "? ? ? P | #G ? ? ? ? | #Y ? ? ? ? | #L ? ? ? ? | #G ? ? ? ? | ? ? ? G | P B G K | R K K G | Y B L G | [W] - | [W] -", "Reference level 36 (11 bottles)");
            Ref(list, 37, N, "RCGOYPLBK", "C ? ? R | O ? ? G | P ? ? Y | R ? ? G | O ? ? Y | P ? ? L | #R ? ? ? ? | [W] - | #B ? ? ? ? | [W] - | #P ? ? ? ?", "Reference level 37 (11 bottles)");
            Ref(list, 38, N, "LCBPKROYG", "#L ? ? ? ? | #C ? ? ? ? | #B ? ? ? ? | #P ? ? ? ? | K L L B | [W] - | #L ? ? ? ? | #L ? ? ? ? | #C ? ? ? ? | P L B L | [W] -", "Reference level 38 (11 bottles)");
            // Eased 2026-11-18 (players needed 5-10 tries). The original, kept to restore later:
            // Ref(list, 39, S, "YORLBKCPG", "O ? Y | L ? R | B ? R | K ? L | Y ? K | O ? C | #R ? ? ? | #P ? ? ? | #L ? ? ? | #O ? ? ? | P ? G | R ? L", "Reference level 39 (12 bottles)");
            // Change: one empty white ramp added (the original starts with no free ramp at all), the Red rope is gone
            // (Orange's door no longer waits on Red, so no chain into Green) and every "?" outside a rope is shown.
            // Target about 10% bot wins.
            Ref(list, 39, S, "YORLBKCPG", "O ? Y | L ? R | B ? R | K ? L | Y ? K | O ? C | ? ? ? | #P ? ? ? | #L ? ? ? | #O ? ? ? | P ? G | R ? L | [W] -", "Reference level 39 (12 bottles + 1 white, eased)");
            Ease(list, 13, 20, 100);
            Ref(list, 40, N, "ORKGBPCYL", "#O ? ? ? ? | #R ? ? ? ? | #K ? ? ? ? | #O ? ? ? ? | #K ? ? ? ? | #O ? ? ? ? | O K K O | B G K O | C P K O | [W] - | [W] -", "Reference level 40 (11 bottles)");
            Ref(list, 41, N, "YKBORGCP", "? ? ? Y | ? ? Y | ? K | ? ? K | ? ? ? K | ? ? ? B | ? ? O | ? R | ? ? Y | ? ? ? G", "Reference level 41 (10 bottles)");
            Ref(list, 42, N, "PLOKRBYG", "O L L P | O R L K | O P B R | ? ? ? R | ? ? ? B | #P ? ? ? ? | #P ? ? ? ? | #P ? ? ? ? | [W] - | [W] -", "Reference level 42 (10 bottles)");
            Ref(list, 43, N, "ROGKCLYBP", "#R ? ? ? ? | #O ? ? ? ? | #R ? ? ? ? | O G O R | C R R K | [W] - | #R ? ? ? ? | #R ? ? ? ? | L ? ? R | L ? ? C | [W] -", "Reference level 43 (11 bottles)");
            Ref(list, 44, H, "RGYBOCPLK", "? ? ? R | ? ? ? G | ? ? ? Y | ? ? ? R | ? ? ? B | ? ? ? O | #R ? ? ? ? | #C ? ? ? ? | #R ? ? ? ? | [W] - | [W] -", "Reference level 44 (11 bottles)");
            Ref(list, 45, N, "YGBROCPLK", "#Y ? ? ? ? | #Y ? ? ? ? | #Y ? ? ? ? | #Y ? ? ? ? | #Y ? ? ? ? | #Y ? ? ? ? | ? ? ? G | ? ? B B | ? R Y R | [W] - | [W] -", "Reference level 45 (11 bottles)");
            Ref(list, 46, N, "POLKYRBGC", "? ? ? P | ? ? ? O | ? ? ? L | ? ? ? K | ? ? ? O | ? ? ? Y | G B R O | C R R B | L O K Y | [W] - | [W] -", "Reference level 46 (11 bottles)");
            Ref(list, 47, N, "LYGBKROCP", "#L ? ? ? ? | #Y ? ? ? ? | #G ? ? ? ? | #G ? ? ? ? | #L ? ? ? ? | #Y ? ? ? ? | K ? B | L ? Y | G ? L | G ? Y | [W] -", "Reference level 47 (11 bottles)");
            Ref(list, 48, N, "GKCORPBYL", "C C K G | R P R O | B O B K | ? ? ? C | ? ? ? R | ? ? ? R | #R ? ? ? ? | #K ? ? ? ? | #C ? ? ? ? | [W] - | [W] -", "Reference level 48 (11 bottles)");
            // Eased 2026-11-18 (players needed 5-10 tries). The original, kept to restore later:
            // Ref(list, 49, S, "OLYCRGBPK", "#O ? ? ? ? | #L ? ? ? ? | #Y ? ? ? ? | O ? ? O | Y ? ? C | R ? ? C | #Y ? ? ? ? | #O ? ? ? ? | L O Y R | [W] - | [W] -", "Reference level 49 (11 bottles)");
            // Change: the Lavender rope is gone (ends the 3-step Orange -> Lavender -> Pink chain), one more empty
            // white ramp rolls in, and every "?" outside a rope is shown. Target about 10% bot wins.
            Ref(list, 49, S, "OLYCRGBPK", "#O ? ? ? ? | ? ? ? ? | #Y ? ? ? ? | O ? ? O | Y ? ? C | R ? ? C | #Y ? ? ? ? | #O ? ? ? ? | L O Y R | [W] - | [W] - | [W] -", "Reference level 49 (11 bottles + 1 white, eased)");
            Ease(list, 8, 15, 100);
            list[list.Count - 1].playtestGames = 0; // kept as first eased (about 9%); not part of the 11% floor
            Ref(list, 50, N, "RPBKYOGC", "? B P R | ? K P P | ? ? ? Y | ? ? O | ? G R O | #P ? ? ? ? | #P ? ? ? ? | #P ? ? ? ? | P | [W] -", "Reference level 50 (10 bottles)");

            // Eased 2026-11-18: levels 14 and 19 (players needed many tries), then levels 10–19 reordered for a
            // smooth climb out of the tutorials. Each moved level keeps its board; the Hard / Super Hard badge
            // follows the slot. To restore the reference order, delete these lines.
            Ease(list[13], 20, 30, 100);
            Ease(list[18], 13, 20, 100);
            Reorder(list, 10, new[] { 11, 17, 12, 10, 13, 15, 16, 14, 18, 19 });
            // Floor 2026-11-18: no level below about 11% bot wins. These were 1–8%.
            // (24 Hard was eased here to 13–20%; it is softened further below, 2026-12-11.)
            Ease(list[28], 13, 20, 100); // 29 Super Hard
            Ease(list[32], 13, 30, 100); // 33
            Ease(list[47], 13, 25, 100); // 48

            // Levels 11–20 softened 2026-11-20: they played harder than 31–40 and were tight from the first move.
            // Target: about halfway between the onboarding (1–10) and levels 31–40, about 65% bot wins on average,
            // and an open start: at most a quarter of bot games may get stuck before a third of the goal is collected.
            // Each row: bot-win band, opening limit. The 10-level rhythm stays (Hard 14, Super Hard 19, resets 15, 20).
            Soften(list[10], 65, 85, 25); // 11
            Soften(list[11], 60, 80, 25); // 12
            // 13 played reference level 10's board as an exact copy, which left no room to open up its start; it
            // now uses that level's nine bottles in screenshot order, like levels 11–50.
            list[12] = RefSpec(13, N, "RYBKGPO", "R Y R Y | B G P O | Y K K K | O P G O | K P G B | ? ? ? G | ? ? ? B | [W] - | [W] -",
                "Reference level 10's bottles (9), softened");
            Soften(list[12], 60, 80, 25); // 13
            Soften(list[13], 45, 60, 30); // 14 Hard
            Soften(list[14], 80, 100, 20); // 15 reset
            Soften(list[15], 60, 80, 25); // 16
            Soften(list[16], 55, 75, 25); // 17
            // 18 played reference level 18's eleven bottles; no split of them gives an open start (at best one color
            // to collect first and most games stuck at once), so it is a generated board of the same size instead.
            list[17] = FreeSpec(18, N, 6, 4, 8, "GRBKPOLY", 4, 1, null, "Generated level 18 (replaces reference level 18)");
            Soften(list[17], 50, 70, 25); // 18
            Soften(list[18], 40, 55, 30); // 19 Super Hard
            Soften(list[19], 75, 100, 20, 1); // 20 VIP rope intro: one way in is the lesson (yellow opens the ropes)

            // Softened 2026-12-11 from live data (Firebase, build 0.0.2, Dec 6–10). Stuck players / players reaching:
            // 21 77%, 24 69% (2.3 tries to win), 30 73% (2.5 tries), 31 90%. The bot jammed in the opening in 80–98%
            // of games on 21, 24 and 30. Hidden models cost players far more than the bot, so 30 and 31 show them on
            // the starting board. Before -> after (bot win, early stuck): 21 26/80 -> 58/23; 24 19/98 -> ~45/64;
            // 30 50/80 -> ~60/58 (start board all shown, "?" only on incoming ramps); 31 60/0 -> ~73/0 (every "?" shown).
            // maxArrangements 60 keeps the bake time down; to restore, delete these lines (and re-enable 24's Ease above).
            Soften(list[20], 50, 70, 25, 1); // 21: first rope level after the intro
            Soften(list[23], 35, 55, 30, 1); // 24 Hard
            list[23].maxArrangements = 60;
            Soften(list[29], 65, 85, 20, 1); // 30 (reset slot, but played as the hardest level)
            list[29].maxArrangements = 60;
            Soften(list[30], 55, 75, 25, 1); // 31
            list[30].revealPercent = 100;
            list[30].maxArrangements = 60;
            // Same data, levels 11–19: 14 got 51% of players stuck (46% of wins needed Extra Ramp) and 16 got 38%,
            // against 4–19% for the rest, Super Hard 19 included (8%). Both now show every model.
            // Before -> after (bot win, early stuck): 14 46/39 -> 71/12; 16 75/23 -> 81/31 (same start board,
            // incoming ramps shown; players jammed mid-level as their 11 hidden models arrived).
            Soften(list[13], 60, 75, 20); // 14 Hard
            list[13].revealPercent = 100;
            Soften(list[15], 70, 90, 20); // 16
            list[15].revealPercent = 100;
            // 11 and 12, same data: 11 got nobody stuck (0 of 345; its third white ramp means moves never run out)
            // and 12 got 19% (55 of 283, the most undos of 9–15). Target about 3% on 11 (like 15) and under 12's 19%.
            // Both keep two white ramps (a third gave 11 no stuck at all) and show every model.
            // Before -> after (bot win, early stuck, "?" models): 11 84/0/14 (3 whites) -> ~98/32/0;
            // 12 ~60/23/6 -> ~85/31/0.
            Soften(list[10], 90, 100, 20); // 11
            list[10].revealPercent = 100;
            list[10].maxExtraWhites = 0;
            Soften(list[11], 72, 90, 15); // 12
            list[11].revealPercent = 100;
            list[11].maxExtraWhites = 0;

            // Levels 51–100, generated 2026-11-18 (no reference video). Same 10-level rhythm; the difficulty is capped:
            // no level under 11% bot wins except Super Hard 99, which is tuned like 49 (about 9%). See Band().
            AddFree(list, 51, N, 6, 4, 8, "LKCRYBGO", 4, 1, "#K", "Generated level 51 (medium)");
            AddFree(list, 52, N, 6, 4, 8, "KCRYBGOP", 4, 1, "#B #O", "Generated level 52 (medium)");
            AddFree(list, 53, N, 6, 4, 8, "CRYBGOPL", 4, 1, "#L #R", "Generated level 53 (medium)");
            AddFree(list, 54, H, 6, 4, 9, "RYBGOPLKC", 7, 1, "#R #B #O", "Generated level 54 (hard)");
            AddFree(list, 55, N, 6, 4, 7, "YBGOPLK", 2, 1, "#P", "Generated level 55 (reset)");
            AddFree(list, 56, N, 6, 4, 8, "BGOPLKCR", 4, 1, "#B", "Generated level 56 (medium)");
            AddFree(list, 57, N, 6, 4, 8, "GOPLKCRY", 4, 1, "#L #C", "Generated level 57 (medium)");
            AddFree(list, 58, N, 6, 4, 9, "OPLKCRYBG", 7, 1, "#K #R", "Generated level 58 (prespike)");
            AddFree(list, 59, S, 6, 4, 9, "PLKCRYBGO", 9, 1, "#B #O #L", "Generated level 59 (superhard)");
            AddFree(list, 60, N, 6, 4, 7, "LKCRYBG", 2, 1, "#B", "Generated level 60 (reset)");
            AddFree(list, 61, N, 6, 4, 8, "KCRYBGOP", 5, 1, "#P", "Generated level 61 (medium)");
            AddFree(list, 62, N, 6, 4, 8, "CRYBGOPL", 5, 1, "#Y #G", "Generated level 62 (medium)");
            AddFree(list, 63, N, 6, 4, 8, "RYBGOPLK", 5, 1, "#P #K", "Generated level 63 (medium)");
            AddFree(list, 64, H, 6, 4, 9, "YBGOPLKCR", 5, 1, "#R #B", "Generated level 64 (hard, tuned)");
            AddFree(list, 65, N, 6, 4, 7, "BGOPLKC", 2, 1, "#C", "Generated level 65 (reset)");
            AddFree(list, 66, N, 6, 4, 8, "GOPLKCRY", 5, 1, "#R", "Generated level 66 (medium)");
            AddFree(list, 67, N, 6, 4, 8, "OPLKCRYB", 5, 1, "#P #K", "Generated level 67 (medium)");
            AddFree(list, 68, N, 6, 4, 9, "PLKCRYBGO", 7, 1, "#B #O", "Generated level 68 (prespike)");
            AddFree(list, 69, S, 6, 4, 9, "LKCRYBGOP", 9, 1, "#L #C #Y", "Generated level 69 (superhard)");
            AddFree(list, 70, N, 6, 4, 7, "KCRYBGO", 2, 1, "#K", "Generated level 70 (reset)");
            AddFree(list, 71, N, 6, 4, 8, "CRYBGOPL", 6, 1, "#O", "Generated level 71 (medium)");
            AddFree(list, 72, N, 6, 4, 8, "RYBGOPLK", 6, 1, "#R #B", "Generated level 72 (medium)");
            AddFree(list, 73, N, 6, 4, 8, "YBGOPLKC", 6, 1, "#O #L", "Generated level 73 (medium)");
            AddFree(list, 74, H, 6, 4, 9, "BGOPLKCRY", 8, 1, "#C #Y #G", "Generated level 74 (hard)");
            AddFree(list, 75, N, 6, 4, 7, "GOPLKCR", 3, 1, "#O", "Generated level 75 (reset)");
            AddFree(list, 76, N, 6, 4, 8, "OPLKCRYB", 6, 1, "#C", "Generated level 76 (medium)");
            AddFree(list, 77, N, 6, 4, 8, "PLKCRYBG", 6, 1, "#G #L", "Generated level 77 (medium)");
            AddFree(list, 78, N, 6, 4, 9, "LKCRYBGOP", 6, 1, "#R #O", "Generated level 78 (prespike, tuned)");
            AddFree(list, 79, S, 6, 4, 9, "KCRYBGOPL", 10, 1, "#Y #G #P", "Generated level 79 (superhard)");
            AddFree(list, 80, N, 6, 4, 7, "CRYBGOP", 3, 1, "#Y", "Generated level 80 (reset)");
            AddFree(list, 81, N, 6, 4, 8, "RYBGOPLK", 7, 1, "#G", "Generated level 81 (medium)");
            AddFree(list, 82, N, 6, 4, 8, "YBGOPLKC", 7, 1, "#K #Y", "Generated level 82 (medium)");
            AddFree(list, 83, N, 6, 4, 8, "BGOPLKCR", 7, 1, "#G #P", "Generated level 83 (medium)");
            AddFree(list, 84, H, 6, 4, 9, "GOPLKCRYB", 6, 1, "#R #B", "Generated level 84 (hard, tuned)");
            AddFree(list, 85, N, 6, 4, 7, "OPLKCRY", 1, 1, "#R", "Generated level 85 (reset, tuned)");
            AddFree(list, 86, N, 6, 4, 8, "PLKCRYBG", 7, 1, "#K", "Generated level 86 (medium)");
            AddFree(list, 87, N, 6, 4, 8, "LKCRYBGO", 7, 1, "#B #O", "Generated level 87 (medium)");
            AddFree(list, 88, N, 6, 4, 9, "KCRYBGOPL", 8, 1, "#Y #G", "Generated level 88 (prespike)");
            AddFree(list, 89, S, 6, 4, 9, "CRYBGOPLK", 9, 1, "#R #B", "Generated level 89 (superhard, tuned)");
            AddFree(list, 90, N, 6, 4, 7, "RYBGOPL", 3, 1, "#O", "Generated level 90 (reset)");
            AddFree(list, 91, N, 6, 4, 8, "YBGOPLKC", 8, 1, "#B", "Generated level 91 (medium)");
            AddFree(list, 92, N, 6, 4, 8, "BGOPLKCR", 8, 1, "#L #C", "Generated level 92 (medium)");
            AddFree(list, 93, N, 6, 4, 8, "GOPLKCRY", 8, 1, "#Y #O", "Generated level 93 (medium)");
            AddFree(list, 94, H, 6, 4, 9, "OPLKCRYBG", 9, 1, "#K #R #B", "Generated level 94 (hard)");
            AddFree(list, 95, N, 6, 4, 7, "PLKCRYB", 4, 1, "#Y", "Generated level 95 (reset)");
            AddFree(list, 96, N, 6, 4, 8, "LKCRYBGO", 8, 1, "#L", "Generated level 96 (medium)");
            AddFree(list, 97, N, 6, 4, 8, "KCRYBGOP", 8, 1, "#Y #G", "Generated level 97 (medium)");
            AddFree(list, 98, N, 6, 4, 9, "CRYBGOPLK", 9, 1, "#P #K", "Generated level 98 (prespike)");
            AddFree(list, 99, S, 6, 4, 9, "RYBGOPLKC", 9, 1, "#R #B", "Generated level 99 (superhard, tuned)");
            AddFree(list, 100, N, 6, 4, 7, "YBGOPLK", 4, 1, "#K", "Generated level 100 (reset)");

            if (list.Count != LevelCount) throw new InvalidOperationException("Level table must hold exactly " + LevelCount + " levels.");
            return list.ToArray();
        }

        static void Add(List<LevelSpec> list, int level, LevelDifficulty difficulty, int ramps, int capacity, int goal,
            string colors, int covered, string layout, string note)
        {
            LevelSpec spec = Create(level, difficulty, ramps, capacity, goal, colors, covered, note);
            LevelSpec.ParseLayout(layout, spec.layout);
            if (spec.layout.Count != ramps)
                throw new FormatException("Level " + level + ": layout has " + spec.layout.Count + " ramps, expected " + ramps + ".");
            for (int r = 0; r < spec.layout.Count; r++)
                if (spec.layout[r].cells.Count > capacity)
                    throw new FormatException("Level " + level + ": ramp " + (r + 1) + " holds more than " + capacity + " models.");
            list.Add(spec);
        }

        /// <summary>Fixes the last added level's incoming ramps (bottles that do not fit in the one row on screen).</summary>
        static void Queue(List<LevelSpec> list, string layout)
        {
            LevelSpec spec = list[list.Count - 1];
            LevelSpec.ParseLayout(layout, spec.queueLayout);
            spec.queueCovered = 0;
        }

        /// <summary>
        /// A level read off the reference video: its bottles in screenshot order (door end first). Capacity 4, one
        /// collection per color; the generator decides which bottles start in the one row on screen.
        /// </summary>
        static void Ref(List<LevelSpec> list, int level, LevelDifficulty difficulty, string colors, string bottles, string note)
        {
            list.Add(RefSpec(level, difficulty, colors, bottles, note));
        }

        static LevelSpec RefSpec(int level, LevelDifficulty difficulty, string colors, string bottles, string note)
        {
            LevelSpec spec = Create(level, difficulty, 6, 4, colors.Length, colors, 0, note);
            LevelSpec.ParseLayout(bottles, spec.reference);
            spec.ramps = Math.Min(LevelSpec.MaxStartRamps, spec.reference.Count);
            spec.queueCovered = 0;
            return spec;
        }

        /// <summary>Makes the last added level gentler: a new bot-win band and how many "?" to show.</summary>
        static void Ease(List<LevelSpec> list, int playtestMin, int playtestMax, int revealPercent)
        {
            Ease(list[list.Count - 1], playtestMin, playtestMax, revealPercent);
        }

        /// <summary>
        /// Plays the levels numbered <paramref name="sources"/> in slots <paramref name="first"/>, first+1, ...
        /// Each keeps the board it was generated with; its number and Hard / Super Hard badge follow the new slot.
        /// </summary>
        static void Reorder(List<LevelSpec> list, int first, int[] sources)
        {
            var picked = new LevelSpec[sources.Length];
            for (int i = 0; i < sources.Length; i++) picked[i] = list[sources[i] - 1];
            for (int i = 0; i < picked.Length; i++)
            {
                LevelSpec spec = picked[i];
                int slot = first + i;
                if (spec.level != slot)
                {
                    spec.movedFrom = spec.level;
                    spec.movedDifficulty = spec.difficulty;
                    spec.level = slot;
                    spec.difficulty = slot > 10 && slot % 10 == 4 ? LevelDifficulty.Hard
                        : slot > 10 && slot % 10 == 9 ? LevelDifficulty.SuperHard : LevelDifficulty.Normal;
                    spec.note += " (moved from level " + spec.movedFrom + ")";
                }
                list[slot - 1] = spec;
            }
        }

        static void Ease(LevelSpec spec, int playtestMin, int playtestMax, int revealPercent)
        {
            spec.playtestMin = playtestMin;
            spec.playtestMax = playtestMax;
            spec.revealPercent = revealPercent;
            spec.playtestGames = 300;
        }

        /// <summary>
        /// An easier level with an open start: a bot-win band plus the most bot games (percent) that may get stuck
        /// in the opening. The generator may show the "?" models and add white parking ramps to get there.
        /// </summary>
        static void Soften(LevelSpec spec, int playtestMin, int playtestMax, int maxEarlyStuck, int minFirstOptions = 2)
        {
            spec.playtestMin = playtestMin;
            spec.playtestMax = playtestMax;
            spec.maxEarlyStuck = maxEarlyStuck;
            spec.revealPercent = -1;
            spec.playtestGames = 150;
            spec.maxExtraWhites = 3;
            spec.minFirstOptions = minFirstOptions;
            spec.maxArrangements = 200;
        }

        static void AddFree(List<LevelSpec> list, int level, LevelDifficulty difficulty, int ramps, int capacity, int goal,
            string colors, int covered, int empties, string locks, string note)
        {
            list.Add(FreeSpec(level, difficulty, ramps, capacity, goal, colors, covered, empties, locks, note));
        }

        static LevelSpec FreeSpec(int level, LevelDifficulty difficulty, int ramps, int capacity, int goal,
            string colors, int covered, int empties, string locks, string note)
        {
            LevelSpec spec = Create(level, difficulty, ramps, capacity, goal, colors, covered, note);
            spec.empties = empties;
            if (!string.IsNullOrEmpty(locks)) LevelSpec.ParseLayout(locks.Replace(' ', '|'), spec.freeLocks);
            return spec;
        }

        static LevelSpec Create(int level, LevelDifficulty difficulty, int ramps, int capacity, int goal, string colors,
            int covered, string note)
        {
            var spec = new LevelSpec
            {
                level = level,
                difficulty = difficulty,
                ramps = ramps,
                capacity = capacity,
                goal = goal,
                colors = LevelSpec.ParseColors(colors),
                covered = covered,
                note = note,
                intro = IntroFor(level),
            };
            spec.role = RoleFor(level, BoardRoleIntro(level));
            spec.breather = spec.role == "reset" || spec.role == "intro";
            Band(spec.role, level, out spec.playtestMin, out spec.playtestMax);
            if (level > 50) spec.playtestGames = level == 99 ? 300 : 150;
            // "?" models also arrive on later ramps once the mechanic exists.
            if (level < 7 || covered == 0) spec.queueCovered = 0;
            else spec.queueCovered = Math.Max(1, covered / 2);
            return spec;
        }

        /// <summary>
        /// The 10-level rhythm, after the reference (Magic Sort, levels 1–30): levels 1–10 onboard with no labels and
        /// grow to a peak at 10; then every ten levels have a Hard at …4, a Super Hard at …9, an easy reset right after
        /// each (…5 and …0, where new mechanics arrive), the longest normal level just before the Super Hard (…8), and
        /// medium levels between. Levels that introduce a mechanic play easy.
        /// </summary>
        public static string RoleFor(int level, LevelIntro intro)
        {
            if (level == 1) return "tutorial";
            if (level <= 10) return level == 10 ? "peak" : intro != LevelIntro.None ? "intro" : "onboarding";
            if (intro != LevelIntro.None && intro != LevelIntro.BothLocks) return "intro";
            switch (level % 10)
            {
                case 4: return "hard";
                case 9: return "superhard";
                case 5:
                case 0: return "reset";
                case 8: return "prespike";
                default: return "medium";
            }
        }

        /// <summary>
        /// The intro a level's board was designed around, which sets its role (easy intro board or not) and so how it
        /// is generated. Levels 2, 3 and 5 were built as the Undo, Hint and Extra Ramp boards before those cards moved
        /// after the tutorial; they keep that role, and 6 and 8 keep theirs, so a re-bake reproduces the same boards.
        /// </summary>
        static LevelIntro BoardRoleIntro(int level)
        {
            switch (level)
            {
                case 2: return LevelIntro.Undo;
                case 3: return LevelIntro.Hint;
                case 5: return LevelIntro.ExtraRamp;
                case 6:
                case 8:
                case 9: return LevelIntro.None; // 9 now carries the Hint card but keeps its board
                default: return IntroFor(level);
            }
        }

        /// <summary>Target PlaytestBot win rate (percent) for each role. The bot is weaker than a person.</summary>
        static void Band(string role, int level, out int min, out int max)
        {
            if (level > 50)
            {
                // Capped curve: a person should beat every level within a few tries.
                switch (role)
                {
                    case "reset": min = 50; max = 72; break; // a breather, not a free win
                    case "medium": min = 20; max = 50; break;
                    case "prespike": min = 15; max = 28; break;
                    case "hard": min = 14; max = 22; break;
                    default: min = level == 99 ? 8 : 13; max = level == 99 ? 12 : 18; break; // superhard
                }
                return;
            }
            switch (role)
            {
                case "tutorial":
                case "intro": min = 50; max = 100; break;
                case "onboarding": min = level <= 4 ? 50 : 20; max = 100; break;
                case "peak": min = 8; max = 45; break;
                case "reset": min = 45; max = 100; break;
                case "medium": min = 12; max = 65; break;
                case "prespike": min = 5; max = 35; break;
                case "hard": min = 2; max = 15; break;
                default: min = 0; max = 6; break; // superhard
            }
        }

        /// <summary>
        /// Which mechanic a level introduces (its card). The boosters come after the guided tutorial (levels 1–4):
        /// Undo at 5, Hint at 6, Extra Ramp at 8 (7 is the garment-bag level). Keep GameConfig's unlock levels in step.
        /// </summary>
        public static LevelIntro IntroFor(int level)
        {
            switch (level)
            {
                // Cards are spaced (2026-12-04): never on back-to-back levels. Extra Ramp has no start card: it unlocks
                // on level 7 and is explained in the "No More Moves" popup the first time the player jams.
                case 1: return LevelIntro.Tutorial;
                case 5: return LevelIntro.Undo;
                case 7: return LevelIntro.Covered;
                case 9: return LevelIntro.Hint;
                case 20: return LevelIntro.VipLock;
                // The count lock is ours, not the reference's: it is introduced where a level first uses one.
                // Levels 31–50 come from the reference too, which has no backstage (count) lock, so neither the
                // count-lock nor the both-locks card is shown; the mechanic stays in the rules for later levels.
                default: return LevelIntro.None;
            }
        }
    }
}

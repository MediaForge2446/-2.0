# ANTIOCHUS 2.0 — מבצע האור האחרון

משחק חדר בריחה קולנועי לחנוכה. גרסת המשחק כוללת רצף פתיחה קולנועי, שחזור שמונת מנגנוני ההגנה, רישום צוות וזיהוי פנים מקומי, ושלוש המשימות הראשונות: MIRROR-01, ARCHIVE-02 ו-NEURAL MAZE. חמש המשימות הנותרות עדיין בפיתוח.

## איך מתחילים

1. מריצים את `Antiochus.Game.exe` מתוך חבילת הפרסום.
2. בהפעלה הראשונה התוכנה יוצרת בשולחן העבודה שני קיצורי דרך: **משחק חנוכה** ו-**בדיקת משחק חנוכה**.
3. המשחק נפתח מיד באותו חלון — אין צורך לסגור חלון הכנה, לעבור לשולחן העבודה או לפתוח קיצור נוסף.
4. לוחצים על **התחלת המשחק** כדי לרשום את הצוות ולהיכנס לרצף הפתיחה. הקיצור הרגיל מפעיל את אותו מסלול גם בהפעלות הבאות.
5. קיצור **בדיקת משחק חנוכה** מיועד למפעיל בלבד ופותח ישירות את מסך רישום/אימות הצוות במצב בדיקות.

## רצף הפתיח — 02:00 דקות

- **00:00–00:20 | חדירה מהירה:** טרמינל חי, קוד זורם, תעבורת נתונים, שיבושי תמונה ואפקטי תקשורת.
- **00:02–00:11 | עקיפת אבטחה:** מסך אזהרה מדומה, סירנה והשתלטות על הרשאות.
- **00:08–00:15 | קריסה:** מסך שגיאה כחול מדומה, הבזקי מסך ורעשי פגיעה.
- **00:11–00:20 | פריסת הווירוס:** `GREEKS_RETURN.EXE`, יומן תקיפה מתחלף וחשיפת אנטיוכוס 2.0.
- **00:21–01:45 | הסיפור והמשימה:** הסבר על שמונת מנגנוני ההגנה ועל שיתוף הפעולה הדרוש כדי לנטרל את הווירוס.
- **01:45–02:00 | שחזור:** שמונת המנגנונים חוזרים בזה אחר זה, עם מד התקדמות, שינויי צבע, יומן שחזור וצלילי אישור. בדיוק ב־02:00 מופיע כפתור **התחלת המשחק**.

## מקשים ובטיחות

- `Esc` מציג יציאה בטוחה.
- `F5` מאתחל את הפתיח ומפעיל מחדש את רצף ההשתלטות.
- המשחק פועל בחלון Windows רגיל במסך מלא. הוא אינו מחליף את Windows Shell, אינו נועל את המחשב ואינו משנה קבצי מערכת. סגירת המשחק מחזירה לשולחן העבודה האמיתי.

## אפקטים קוליים וקריינות

המשחק משלב עכשיו קובצי MP3 מוכנים של Mixkit Free Sound Effects — פגיעות קולנועיות עמוקות, Whoosh, Riser, Glitch, Power-up, פעימות לב, צלילי מערכת ואפקטי הצלחה. קובצי השמע נארזים בתוך חבילת הפרסום בתיקייה `Assets/Sfx`, ולכן אין צורך באינטרנט בזמן המשחק. אם קובץ חסר, נשארת שכבת גיבוי מקומית.

האפקטים מגיעים מספריית Mixkit ומשולבים כחלק מהמשחק, לא כספריית צלילים עצמאית. תנאי הרישיון: [Mixkit Free Sound Effects License](https://mixkit.co/license/#sfxFree).

לקריינות משתמשים בקול עברי של Windows (Asaf) דרך SAPI. אם לא מותקן קול עברי, הקריינות לא תושמע והמשחק יציג הנחיה להוסיף קול עברי דרך **הגדרות Windows > נגישות > קורא טקסטים > הוסף קולות**. הכתוביות ואפקטי הקול ממשיכים לפעול גם ללא קול. זו קריינות TTS, לא הקלטה אנושית.

## רצף השחזור המחודש

מסך השחזור בנוי כחדר בקרה קולנועי: ליבת שחזור מרכזית, שלוש טבעות מסתובבות, זרימת חלקיקי אנרגיה לכיוון הליבה, שמונה יחידות הגנה נפרדות עם שינוי מצב, פעימת אור והילה בכל חיבור מוצלח, שכבת Scanline ונתוני Telemetry חיים. כל אחת משמונה היחידות עוברת ממצב נעול לאימות חיבור, ובסיום הליבה של אנטיוכוס מבודדת.

## בנייה

נדרש .NET 8 SDK ו־Windows עם WPF:

```powershell
dotnet restore ANTIOCHUS-2.0.sln
dotnet build ANTIOCHUS-2.0.sln -c Release
dotnet publish src/Antiochus.Game/Antiochus.Game.csproj -c Release -r win-x64 --self-contained true -o artifacts/Antiochus-win-x64
```

GitHub Actions מריץ Restore, Build, Publish ומעלה את תיקיית הפרסום כ־Artifact. הפרסום הוא self-contained x64 וכולל את ‎.NET Desktop Runtime, כך שאין צורך להתקין ‎.NET בנפרד במחשב המשחק.

## גבולות הגרסה

הפתיח מסתיים בכפתור **התחלת המשחק**. לאחריו נפתח מסך הכרת הצוות; עם סיום הרישום נפתחת MIRROR-01. תדריך המשימה מוצג לפני תחילת הזמן. שעון 60 הדקות מתחיל רק בלחיצה על **„הפעלת המבצע”** ונשאר משותף לשלוש החידות הראשונות. כל משתתף עובר קודם אימות פנים; קוד גיבוי אישי נפתח רק במקרה של כשל, עמימות או מצלמה/מודל שאינם זמינים. הצלחה ב-MIRROR-01 מדליקה את הנר הראשון, הצלחה ב-ARCHIVE-02 את השני והצלחה ב-NEURAL MAZE את השלישי. חמש המשימות הנותרות עדיין אינן ממומשות.

## הכרת הצוות וזיהוי חוזר

במסך הכרת הצוות רושמים כל משתתף בנפרד באמצעות מצלמת המחשב. לכל משתתף נוצר כינוי, נלכדות 12 דגימות תבנית פנים ונוצר קוד גיבוי אישי אקראי בן שש ספרות. יש לשמור את הקוד אצל המפעיל/המשתתף. בפרופילים קיימים, כל שלב במשחק דורש אימות פנים קודם; קוד הגיבוי נפתח רק אם אין פנים בפריים, יש כמה פנים, ההתאמה חלשה/עמומה, מזוהה אדם אחר, או שהמצלמה/מודל אינם זמינים.

- זיהוי הפנים מתבצע על המחשב בלבד באמצעות OpenCV YuNet ו-SFace; אין העלאת תמונות או וידאו לענן.
- המשחק אינו שומר תמונות פנים או קטעי וידאו. הוא שומר את תבנית הפנים הממוצעת ואת דגימות התבנית המספריות, מוצפנות באמצעות Windows DPAPI לחשבון Windows הנוכחי.
- רישום ראשוני של משתתף דורש מצלמה פעילה. קוד הגיבוי הוא מסלול חלופי לאימות פרופיל שכבר נרשם — הוא אינו יכול ליצור פרופיל פנים חדש.
- יש לקבל הסכמה מפורשת לפני רישום. למשתתפים מתחת לגיל 18 נדרשת הסכמת הורה/אפוטרופוס.
- זיהוי הפנים מיועד לנוחות ולזיהוי בתוך המשחק בלבד; הוא אינו מערכת אבטחה חסינה להצגת תמונה/מסך או התחזות. אין להשתמש בו לאימות רגיש או לקבלת החלטות בעלות משמעות מחוץ למשחק.
- אפשר למחוק את כל הפרופילים המקומיים מתוך מסך הצוות. המחיקה לצמיתות מסירה גם את תבניות הפנים וגם את קודי הגיבוי השמורים.

מודלי YuNet ו-SFace נארזים מקומית בחבילת Windows תחת `Assets/Models`. רישיונות המודלים מצורפים לצד הקבצים.
## MIRROR-01 — Stage 1 ready-to-test flow

The first puzzle is the Hebrew Atbash/reflection cipher. The on-screen fragment is **ביב** and the correct answer is **שמש**. A correct answer lights candle 1 and awards the SUN-SEAL-01 token.

### Desktop shortcuts

The first normal launch creates two shortcuts:

- **משחק חנוכה** — normal play, including the cinematic takeover and recovery sequence.
- **בדיקת משחק חנוכה** — test launcher. Opens the team registration / identity screen directly and skips the two-minute intro and recovery sequence.

### Test-mode keyboard shortcuts

All developer shortcuts are disabled in normal play. Launch `Antiochus.Game.exe --test-mode` to show the main window in test mode. The desktop shortcut `בדיקת משחק חנוכה` launches test mode directly into team enrollment.

**Main window**
- F1 — show the available test shortcuts.
- F6 — jump to team enrollment and continue through the game.
- F7 — skip the cinematic takeover/recovery and show the Start button.
- F8 — open MIRROR-01 directly.
- F9 — open ARCHIVE-02 directly.
- F10 — open NEURAL MAZE directly.
- F5 — replay the cinematic intro.

**MIRROR-01**
- F1 — show puzzle test keys.
- F6 — bypass team verification.
- F7 — reveal the next hint without a time penalty.
- F8 — mark the puzzle solved.
- F9 — add five minutes.
- F10 — reset the shared mission clock to 60:00.

**ARCHIVE-02**
- F1 — show puzzle test keys.
- F6 — bypass team verification.
- F7 — advance one sub-stage at a time; repeat to complete all four parts.
- F8 — solve the puzzle immediately.

**NEURAL MAZE**
- F1 — show puzzle test keys.
- F6 — bypass team verification and show the briefing.
- F7 — collect the next relay; after all three relays, press F7 again to complete the exit.
- F8 — solve the maze immediately.


## ARCHIVE-02 — חידת הגנזך (10–12 דקות)

משימה שנייה נפתחת אוטומטית לאחר הצלחת MIRROR-01. היא מחייבת אימות פנים של כל חברי הצוות, עם קוד גיבוי רק במקרה של כשל/עמימות בזיהוי.

1. **ציר זמן:** סדרו את ארבעת מסמכי הארכיון לפי סדר האירועים ההיסטורי. הקוד הוא BDCA.
2. **שני שידורי QR:** סרקו את שני הקודים שמוצגים במחשב בשני טלפונים נפרדים. אין צורך באינטרנט או באפליקציה מיוחדת. העבירו את אסימוני ALPHA ו-BRAVO למחשב.
3. **פענוח קיסר:** פענחו VKHOI בהזזה של שלוש אותיות לאחור. התוצאה SHELF מפנה למדף הספרים.
4. **חיפוש בבית:** במדף הספרים נמצאת מעטפה ARCHIVE-02. הכרטיסים מוסתרים בארבעה מקומות בבית; אספו אותם לפי הרמזים שמופיעים בתוכנה.
5. **מנגנון סדר:** השתמשו בארבעת כללי המעטפה כדי לסדר את הממצאים. קוד השחרור הוא 6492. הצלחה מדליקה את הנר השני ומעניקה ARCHIVE-SEAL-02.

### הכנת המרחב הפיזי

הדפיסו את `Printables/PuzzleTwo-PrintPack.html` מתוך חבילת הפרסום או ישירות מהמאגר. דף ההכנה מיועד למפעיל בלבד. החביאו את ארבעת הכרטיסים במיקומים המומלצים, והניחו את מסמך הסידור בתוך מעטפה על מדף הספרים. אין להציג לשחקנים את דף המפעיל.

### קיצורי בדיקה ל-ARCHIVE-02

במצב בדיקות בלבד:
- **F1** — הצגת קיצורי הבדיקה.
- **F6** — דילוג על אימות הצוות.
- **F7** — מעבר לשלב הבא במבצע.
- **F8** — השלמת ARCHIVE-02 והדלקת הנר השני.

הקודים וה־QR נוצרים מקומית בזמן הריצה. שני הטלפונים צריכים רק מצלמה/קורא QR מובנה; התוכנה אינה פותחת שרת רשת ואינה שולחת מידע החוצה.


## Global operation countdown — missions 01–03

The game uses a single **60-minute countdown** for the whole operation. It starts when the team presses **הפעלת המבצע** in MIRROR-01. It is shared by MIRROR-01, ARCHIVE-02 and NEURAL MAZE and is not reset or paused when moving between windows, team-authentication screens or mission briefings.

- Wrong MIRROR-01 answer: **−30 seconds**.
- Each regular MIRROR-01 hint: **−2 minutes**.
- Wrong ARCHIVE-02 timeline, QR token, Caesar decoding or final ledger code: **−30 seconds per wrong submission**.
- Wrong face-recovery PIN in any mission: **−30 seconds**.
- NEURAL MAZE firewall trap: **−12 seconds**, then roll back to the last relay checkpoint; the trap remains active until the mission is completed.
- Ordinary maze walls only block movement; they do not subtract time.
- When the shared clock reaches 00:00, the current mission locks. Normal play cannot restart the clock or create a free retry.
- There is no bonus-time question mechanic yet. That is a later feature, not part of this build.

The six-minute NEURAL MAZE figure is the intended play duration, **not a separate timer**. Its UI displays the remaining time from the shared one-hour operation clock.

## NEURAL MAZE — Mission 03

After ARCHIVE-02 succeeds, the third puzzle opens. The group controls a blue marker using arrow keys or W/A/S/D, collects three energy relays (A/B/C), avoids red firewall traps and reaches the exit (E). Each collected relay becomes the next checkpoint. The exit only opens after all three relays are collected. The reward token is `MAZE-SEAL-03`.

The maze is generated deterministically for repeatable testing. It is intended for approximately six minutes of collaborative navigation. Hitting a red trap costs 12 seconds; regular walls simply block movement. Incorrect recovery PINs cost 30 seconds.

## Operator guide and printables

The full Hebrew operator instructions for MIRROR-01, ARCHIVE-02 and NEURAL MAZE are in `Printables/Operator-Guide-Three-Puzzles.md`. It contains the operator-only answers, setup locations, penalties and test shortcuts. `Printables/PuzzleTwo-PrintPack.html` contains the physical clue cards and envelope insert.

**Important:** operator answers and printables are no longer placed inside the player-facing game folder. GitHub Actions publishes them as a separate `ANTIOCHUS-Operator-Materials` artifact, while `ANTIOCHUS-2.0-win-x64` contains only the game and runtime assets.


## UI and flow quality pass

- First launch now creates the desktop shortcuts and opens the game directly. It no longer displays an intermediate window that tells the player to close the app and reopen a shortcut.
- Only one game process can run at a time; a second launch explains that the game is already open instead of creating competing windows.
- The main window shows the shared mission countdown whenever a puzzle has been started, including after returning from a puzzle.
- Mission time uses a monotonic stopwatch-based calculation, so a blocked or busy UI thread does not silently pause the countdown.
- Puzzle windows have a visible exit control and an Escape/close confirmation. Leaving a puzzle does not stop the clock; reopening the current puzzle restarts that puzzle from its beginning while preserving remaining mission time.
- Puzzle layouts use scrollable content and a smaller minimum window size for laptop displays, with Hebrew language/font settings applied consistently.


### Maze difficulty and fair-routing update

NEURAL MAZE keeps the 20 cross-passages and now uses a longer junction-to-junction route with eight active firewall fields — two in each checkpoint sector. The direct-looking corridor is deliberately risky; each sector has at least one verified hazard-free bypass, but the bypass is longer and requires reading junctions rather than following the obvious line. A collision costs 12 seconds and rolls the player back to the last checkpoint (START or the most recently collected relay). The red field stays active, so repeating the same failed route causes another penalty. The relays remain saved after rollback, and the exit opens only after A, B and C are collected.

### Player-facing clue cleanup

ARCHIVE-02 no longer displays the chronology answer hints, the exact shelf/envelope location, the operator-only prep note or the physical ledger's ordering rules. Incorrect-answer feedback no longer explains the solution method or chronology. Those details remain in the separate operator-materials artifact.




## Face authentication recovery and diagnostics

The face-auth window now attempts the Sunplus camera through DirectShow and then Media Foundation. If camera startup, the YuNet/SFace models, or frame processing fails, the game stops the failing camera pipeline, opens the already-enrolled player's recovery-code path, and records the exception locally. Native camera handles are released before the next player's authentication window can open, preventing overlapping camera sessions.

The diagnostic log is stored at:

`%LOCALAPPDATA%\\Antiochus20\\logs\\game-diagnostics.log`

The log contains exception details and camera backend information only. It does **not** store camera frames, face images, face embeddings, or recovery PIN values.

The Windows CI pipeline runs `Antiochus.Game.exe --face-engine-smoke` after packaging the ONNX files. This verifies that the native OpenCV runtime and both YuNet/SFace models load on Windows; it does not replace a physical test of the Sunplus RGB/IR cameras.

The enrollment/authentication window now uses the same dark navy, cyan and gold visual system as the three mission windows instead of switching to a bright light theme.

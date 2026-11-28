using System;
using System.Collections.Generic;
using UnityEngine;

namespace EndlessCarChase
{
    /// <summary>
    /// Why an endless shift ended
    /// </summary>
    public enum TaxiShiftEnd
    {
        None = 0,
        TimeUp = 1,    // «وقت شیفت تموم شد»
        Wrecked = 2,   // «ماشینت از کار افتاد»
        Arrested = 3,  // «دستگیر شدی!»: caught by the police at a high wanted level
        License = 4,   // «گواهینامه‌ات ضبط شد»: too many penalty points
        Fired = 5,     // «از تاکسیرانی اخراج شدی»: the last passengers rated the rides too low
        Bankrupt = 6,  // «ورشکست شدی»: the fines of the shift are far more than its fares
        Strikes = 7,   // «سه خطا!»: three passengers let down
    }

    /// <summary>
    /// The values of the shift's loss rules ( ECCEndlessMode.lossRules, tweakable in the Inspector )
    /// </summary>
    [Serializable]
    public class TaxiShiftLossRules
    {
        [Tooltip("Caught by the police with at least this many wanted stars ends the shift ( fewer: only the fine )")]
        public int arrestStars = 3;

        [Tooltip("Penalty points on the driving license that end the shift")]
        public int licenseMax = 12;

        [Tooltip("Seconds without a seen violation that take one penalty point away")]
        public float licenseCoolTime = 25;

        [Tooltip("How many of the last passengers' ratings are averaged")]
        public int firedWindow = 5;

        [Tooltip("The average is only judged after this many rides")]
        public int firedMinRides = 4;

        [Tooltip("The taxi company lets the driver go when the recent average is below this")]
        public float firedAverage = 2.5f;

        [Tooltip("The shift ends when the fines are this many coins more than the fares of the shift")]
        public int bankruptDebt = 100;

        [Tooltip("Passengers let down ( an accepted ride that gave up, a late hurry passenger, a lost follow ride ) that end the shift")]
        public int maxStrikes = 3;

        [Tooltip("Seconds added by the second chance after the shift clock ran out")]
        public float secondChanceTime = 30;
    }

    /// <summary>
    /// The loss rules of the endless shift, as plain logic ( no Unity objects, tested in Tools/LogicTests ).
    /// The shift ( ECCEndlessMode ) feeds it the seen violations, the ratings, the let-down passengers and the money,
    /// and ends when one of the checks returns a reason. Also writes the Persian texts of the loss card
    /// </summary>
    public class TaxiShiftLoss
    {
        public readonly TaxiShiftLossRules rules;

        public int LicensePoints { get; private set; }
        public int Strikes { get; private set; }
        public string LastStrike { get; private set; }

        // The violation that gave the most penalty points in this shift ( for the loss card )
        public TaxiViolation WorstViolation { get; private set; }
        public int ArrestedStars { get; private set; }

        // Coins of debt already forgiven by a second chance
        int forgiven;
        float licenseClean;
        int worstPoints;
        readonly Queue<int> ratings = new Queue<int>();

        public TaxiShiftLoss(TaxiShiftLossRules rules)
        {
            this.rules = rules ?? new TaxiShiftLossRules();
        }

        // ----- License points -----

        /// <summary>
        /// The penalty points of a violation someone saw ( unseen ones only warn and give none )
        /// </summary>
        public static int PointsFor(TaxiViolation violation)
        {
            switch (violation)
            {
                case TaxiViolation.RedLight: return 3;
                case TaxiViolation.TrafficCrash: return 3;
                case TaxiViolation.RamPolice: return 4;
                case TaxiViolation.WreckPolice: return 6;
                case TaxiViolation.IgnoredPolice: return 3;
                case TaxiViolation.Sidewalk: return 2;
                default: return 1; // wrong way, ramming a taxi, speeding, blocking a crossroad
            }
        }

        public TaxiShiftEnd AddViolation(TaxiViolation violation)
        {
            int points = PointsFor(violation);

            LicensePoints = Mathf.Min(rules.licenseMax, LicensePoints + points);
            licenseClean = 0;

            if (points > worstPoints)
            {
                worstPoints = points;
                WorstViolation = violation;
            }

            return LicensePoints >= rules.licenseMax ? TaxiShiftEnd.License : TaxiShiftEnd.None;
        }

        /// <summary>
        /// Clean driving slowly takes the penalty points away
        /// </summary>
        public void Tick(float deltaTime)
        {
            if (LicensePoints <= 0 || rules.licenseCoolTime <= 0) return;

            licenseClean += deltaTime;

            if (licenseClean >= rules.licenseCoolTime)
            {
                licenseClean = 0;
                LicensePoints--;
            }
        }

        public bool LicenseInDanger
        {
            get { return LicensePoints >= rules.licenseMax - 4; }
        }

        // ----- The taxi company: the recent ratings -----

        public TaxiShiftEnd AddRating(int rating)
        {
            ratings.Enqueue(Mathf.Clamp(rating, 1, 5));

            while (ratings.Count > Mathf.Max(1, rules.firedWindow)) ratings.Dequeue();

            return IsFired ? TaxiShiftEnd.Fired : TaxiShiftEnd.None;
        }

        public int RecentRides
        {
            get { return ratings.Count; }
        }

        public float RecentAverage
        {
            get
            {
                if (ratings.Count == 0) return 5;

                int sum = 0;

                foreach (int rating in ratings) sum += rating;

                return sum / (float)ratings.Count;
            }
        }

        bool IsFired
        {
            get { return ratings.Count >= rules.firedMinRides && RecentAverage < rules.firedAverage; }
        }

        /// <summary>
        /// True when one more bad ride could get the driver fired
        /// </summary>
        public bool RatingInDanger
        {
            get { return ratings.Count >= rules.firedMinRides - 1 && RecentAverage < rules.firedAverage + 0.6f; }
        }

        // ----- Let-down passengers -----

        public TaxiShiftEnd AddStrike(string reason)
        {
            Strikes = Mathf.Min(rules.maxStrikes, Strikes + 1);
            LastStrike = reason;

            return Strikes >= rules.maxStrikes ? TaxiShiftEnd.Strikes : TaxiShiftEnd.None;
        }

        // ----- Money -----

        /// <summary>
        /// Coins of fines the fares of the shift don't cover
        /// </summary>
        public int Debt(int fined, int earned)
        {
            return Mathf.Max(0, fined - earned - forgiven);
        }

        public TaxiShiftEnd CheckDebt(int fined, int earned)
        {
            return rules.bankruptDebt > 0 && Debt(fined, earned) >= rules.bankruptDebt ? TaxiShiftEnd.Bankrupt : TaxiShiftEnd.None;
        }

        // ----- The police -----

        public TaxiShiftEnd CheckArrest(int stars)
        {
            if (stars < Mathf.Max(1, rules.arrestStars)) return TaxiShiftEnd.None;

            ArrestedStars = stars;

            return TaxiShiftEnd.Arrested;
        }

        // ----- The second chance ( a rewarded video, once per shift ) -----

        /// <summary>
        /// Takes back what ended the shift, so it can go on. The clock ( TimeUp ) and the car ( Wrecked ) are handled
        /// by the shift itself
        /// </summary>
        public void Forgive(TaxiShiftEnd reason, int fined, int earned)
        {
            switch (reason)
            {
                case TaxiShiftEnd.License:
                    LicensePoints = rules.licenseMax / 2;
                    licenseClean = 0;
                    break;

                case TaxiShiftEnd.Fired:
                    ratings.Clear();
                    break;

                case TaxiShiftEnd.Bankrupt:
                    forgiven += Debt(fined, earned);
                    break;

                case TaxiShiftEnd.Strikes:
                    Strikes = 0;
                    break;
            }
        }

        // ----- The texts of the loss card -----

        public static string GetTitle(TaxiShiftEnd reason)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Wrecked: return "ماشینت از کار افتاد!";
                case TaxiShiftEnd.Arrested: return "دستگیر شدی!";
                case TaxiShiftEnd.License: return "گواهینامه‌ات ضبط شد!";
                case TaxiShiftEnd.Fired: return "از تاکسیرانی اخراج شدی!";
                case TaxiShiftEnd.Bankrupt: return "ورشکست شدی!";
                case TaxiShiftEnd.Strikes: return "سه خطا!";
                default: return "وقت شیفت تموم شد!";
            }
        }

        public static string GetIcon(TaxiShiftEnd reason)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Wrecked: return "Icons/fire";
                case TaxiShiftEnd.Arrested: return "Icons/lock";
                case TaxiShiftEnd.License: return "Icons/shield";
                case TaxiShiftEnd.Fired: return "Icons/star";
                case TaxiShiftEnd.Bankrupt: return null; // the dollar coin
                case TaxiShiftEnd.Strikes: return "Icons/close";
                default: return "Icons/clock";
            }
        }

        public static Color GetColor(TaxiShiftEnd reason)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Wrecked: return new Color(0.93f, 0.42f, 0.2f, 1);
                case TaxiShiftEnd.Arrested: return new Color(0.2f, 0.42f, 0.9f, 1);
                case TaxiShiftEnd.License: return new Color(0.55f, 0.36f, 0.97f, 1);
                case TaxiShiftEnd.Fired: return new Color(0.95f, 0.6f, 0.1f, 1);
                case TaxiShiftEnd.Bankrupt: return new Color(0.2f, 0.65f, 0.4f, 1);
                case TaxiShiftEnd.Strikes: return new Color(0.95f, 0.33f, 0.36f, 1);
                default: return new Color(0.25f, 0.66f, 0.96f, 1);
            }
        }

        /// <summary>
        /// One sentence on what happened, with this shift's numbers
        /// </summary>
        public string Describe(TaxiShiftEnd reason, int fined, int earned)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Wrecked:
                    return "ماشینت اون‌قدر ضربه خورد که دیگه روشن نشد.";

                case TaxiShiftEnd.Arrested:
                    return "با " + ECCUIKit.PersianDigits(Mathf.Max(ArrestedStars, rules.arrestStars)) + " ستاره‌ی تعقیب ایستادی و پلیس دستگیرت کرد.";

                case TaxiShiftEnd.License:
                    return ECCUIKit.PersianDigits(rules.licenseMax) + " نمره‌ی منفی گرفتی. بدترین تخلف: " + TaxiPolice.GetName(WorstViolation) + ".";

                case TaxiShiftEnd.Fired:
                    return "میانگین امتیاز " + ECCUIKit.PersianDigits(Mathf.Max(1, ratings.Count)) + " مسافر آخرت " + TaxiDriverRank.FormatRating(RecentAverage) + " ستاره بود و شرکت دیگه بهت مسافر نداد.";

                case TaxiShiftEnd.Bankrupt:
                    return "جریمه‌هات " + ECCUIKit.PersianDigits(fined) + " سکه شد، ولی فقط " + ECCUIKit.PersianDigits(earned) + " سکه کرایه گرفتی.";

                case TaxiShiftEnd.Strikes:
                    return ECCUIKit.PersianDigits(rules.maxStrikes) + " بار مسافر رو ناامید کردی. آخریش: " + (string.IsNullOrEmpty(LastStrike) ? "مسافر ناراضی" : LastStrike) + ".";

                default:
                    return "ساعت شیفت به صفر رسید و دیگه مسافری نرسوندی.";
            }
        }

        /// <summary>
        /// A short tip for the next shift
        /// </summary>
        public static string GetTip(TaxiShiftEnd reason)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Wrecked: return "به ماشین‌ها و دیوارها نکوب؛ ترمز به‌موقع ماشین رو سالم نگه می‌داره.";
                case TaxiShiftEnd.Arrested: return "وقتی ستاره‌ها زیاد شد، نایست؛ از پلیس دور شو تا ستاره‌ها کم بشن.";
                case TaxiShiftEnd.License: return "چراغ قرمز و تصادف بیشترین نمره‌ی منفی رو دارن. با رانندگی تمیز، نمره‌ها کم‌کم پاک می‌شن.";
                case TaxiShiftEnd.Fired: return "آروم برون، ضربه نزن و وسط دایره ترمز کن تا مسافرها ستاره‌ی بیشتری بدن.";
                case TaxiShiftEnd.Bankrupt: return "هر جریمه از درآمدت کم می‌شه. جلوی دوربین و پلیس گشت قانون رو رعایت کن.";
                case TaxiShiftEnd.Strikes: return "مسافر عجول رو زود برسون، ماشین تعقیب رو گم نکن و سفری رو که قبول کردی ول نکن.";
                default: return "مسافرهای نزدیک رو انتخاب کن؛ هر سفر خوب وقت بیشتری به شیفت اضافه می‌کنه.";
            }
        }

        /// <summary>
        /// The rewarded video button of the second chance
        /// </summary>
        public string SecondChanceLabel(TaxiShiftEnd reason)
        {
            switch (reason)
            {
                case TaxiShiftEnd.Arrested: return "تماشای ویدئو و آزادی با وثیقه";
                case TaxiShiftEnd.License: return "تماشای ویدئو و پس گرفتن گواهینامه";
                case TaxiShiftEnd.Fired: return "تماشای ویدئو و یه فرصت دیگه از شرکت";
                case TaxiShiftEnd.Bankrupt: return "تماشای ویدئو و بخشیدن بدهی";
                case TaxiShiftEnd.Strikes: return "تماشای ویدئو و پاک شدن خطاها";
                default: return "تماشای ویدئو و " + ECCUIKit.PersianDigits(Mathf.RoundToInt(rules.secondChanceTime)) + " ثانیه وقت بیشتر";
            }
        }
    }
}

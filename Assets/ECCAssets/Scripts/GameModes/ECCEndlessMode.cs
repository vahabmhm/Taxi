using UnityEngine;

namespace EndlessCarChase.Modes
{
    /// <summary>
    /// The endless mode of the taxi game: an endless shift in the city. The shift clock runs down; every passenger
    /// brought to their destination adds time to it ( more for a good ride ) and pays the fare. The longer the shift,
    /// the more rival taxis are on the streets and the more demanding the passengers. The police only come after a
    /// violation ( TaxiPolice ). The shift ends when ( TaxiShiftLoss ):
    /// - the clock runs out, or the taxi is wrecked
    /// - the police catch the taxi at 3 wanted stars or more ( fewer: only the fine )
    /// - the driving license gets 12 penalty points ( seen violations; clean driving takes them away slowly )
    /// - the last passengers' average rating falls below 2.5 ( the taxi company lets the driver go )
    /// - the fines are 100 coins more than the fares of the shift ( bankrupt )
    /// - three passengers were let down ( an accepted ride gave up, a hurry passenger arrived late, a follow ride lost )
    /// Once per shift a rewarded video takes back what ended it ( not for a wreck: ECCRevive has its own offer ).
    /// The result screen tells why the shift ended on a colored card. The record is the money earned in one shift.
    /// Add this component to the GameController object to tweak its values, otherwise it's added with the defaults.
    /// </summary>
    public class ECCEndlessMode : ECCGameModeBase
    {
        [Header("Shift")]
        [Tooltip("Seconds on the shift clock at the start")]
        public float startTime = 75;

        [Tooltip("The most seconds the shift clock can hold")]
        public float maxTime = 150;

        [Tooltip("Seconds added for a delivered passenger, plus the bonus per rating star")]
        public float timePerDelivery = 8;
        public float timePerStar = 2;

        [Tooltip("Extra seconds for a VIP")]
        public float vipTimeBonus = 12;

        [Header("Rivals")]
        [Tooltip("Rival taxis at the start, and the most of them")]
        public int startRivals = 1;
        public int maxRivals = 4;

        [Tooltip("Seconds of the shift until one more rival taxi joins")]
        public float rivalInterval = 60;

        [Tooltip("Seconds between two VIP passengers")]
        public float vipInterval = 70;

        [Header("Loss rules")]
        public TaxiShiftLossRules lossRules = new TaxiShiftLossRules();

        [Header("HUD")]
        [Tooltip("Position of the shift clock, measured from the top center of the screen")]
        public Vector2 hudPosition = new Vector2(0, -110);

        /// <summary>
        /// The wanted stars of the taxi ( kept under this name for the missions and the old HUD )
        /// </summary>
        public int WantedLevel
        {
            get { return TaxiPolice.Instance ? TaxiPolice.Instance.MaxStarsThisRun : 0; }
        }

        /// <summary>
        /// The shift clock, from 0 ( empty ) to 1 ( full )
        /// </summary>
        public float LevelProgress
        {
            get { return Mathf.Clamp01(TimeLeft / Mathf.Max(1, maxTime)); }
        }

        public float TimeLeft { get; private set; }

        public float Elapsed { get; private set; }

        /// <summary>
        /// The shift's loss rules and their counters ( license points, let-down passengers, recent ratings )
        /// </summary>
        public TaxiShiftLoss Loss { get; private set; }

        /// <summary>
        /// Why the shift ended ( None while it goes on )
        /// </summary>
        public TaxiShiftEnd EndReason { get; private set; }

        /// <summary>
        /// Coins of fines the fares of this shift don't cover
        /// </summary>
        public int Debt
        {
            get { return Loss != null && session ? Loss.Debt(Fined, session.PlayerEarned) : 0; }
        }

        int Fined
        {
            get { return TaxiPolice.Instance ? TaxiPolice.Instance.TotalFined : 0; }
        }

        int Earned
        {
            get { return session ? session.PlayerEarned : 0; }
        }

        public override GameModeType ModeType
        {
            get { return GameModeType.Endless; }
        }

        TaxiSession session;
        TaxiShiftHUD hud;
        TaxiCityEvents events;
        int rivalsJoined;
        bool lowTimeWarned;
        bool ended;
        bool offerOpen;
        bool secondChanceUsed;
        bool licenseWarned, ratingWarned, debtWarned, arrestWarned;

        public override void Initialize(ECCGameController controller)
        {
            base.Initialize(controller);

            TimeLeft = startTime;
            Elapsed = 0;
            Loss = new TaxiShiftLoss(lossRules);
            EndReason = TaxiShiftEnd.None;
        }

        /// <summary>
        /// The endless mode keeps the original high score key, so existing records are kept
        /// </summary>
        public override string GetHighScoreKey(string sceneKey)
        {
            return sceneKey;
        }

        /// <summary>
        /// The passengers of the shift: at first mostly normal ones, then more of the demanding kinds
        /// </summary>
        public static TaxiRules ShiftRules(float elapsed, int rivals, float vipInterval)
        {
            return ShiftRules(elapsed, rivals, vipInterval, TaxiDriverRank.FollowUnlocked);
        }

        /// <summary>
        /// The shift's rules. Follow passengers ( «دنبال اون ماشین برو!» ) come once the driver's rank opened them, after
        /// the first half minute
        /// </summary>
        public static TaxiRules ShiftRules(float elapsed, int rivals, float vipInterval, bool follow)
        {
            float harder = Mathf.Clamp01(elapsed / 240);

            float followWeight = follow && elapsed >= 30 ? Mathf.Lerp(0.6f, 1.2f, harder) : 0;

            return new TaxiRules
            {
                waitingPassengers = 6,
                rivals = rivals,
                kindWeights = new float[] { 10, Mathf.Lerp(1, 4, harder), 0, Mathf.Lerp(1, 3, harder), Mathf.Lerp(0.5f, 2, harder), Mathf.Lerp(0.5f, 3, harder), followWeight },
                vipInterval = vipInterval,
                police = true,
                fareMultiplier = 1,
                rideRequests = true,
                passengerWishes = true,
            };
        }

        /// <summary>
        /// Seconds between two VIPs: sooner for a well ranked driver
        /// </summary>
        float VipInterval
        {
            get { return vipInterval * TaxiDriverRank.VipIntervalMultiplier; }
        }

        public override void OnGameStarted()
        {
            // The taxi drives through the endless city
            ECCCityWorld.Enable(gameController);

            ECCCameraFraming.Apply();

            // The endless shift follows the clock: at night ( 19:00 to 6:00 ) the city is dark, with headlights
            if (ECCNightMode.IsNightTime) ECCNightMode.Enable(gameController);

            // No money for just driving around: the fares are the income
            gameController.CancelInvoke("ScorePerSecond");

            string carName = gameController.playerObject ? gameController.playerObject.name.Replace("(Clone)", string.Empty) : string.Empty;

            rivalsJoined = startRivals;

            session = TaxiSession.Begin(gameController, ShiftRules(0, startRivals, VipInterval), carName);

            TaxiSession.Delivered += OnDelivered;
            TaxiSession.AcceptedGaveUp += OnAcceptedGaveUp;
            TaxiPolice.Witnessed += OnWitnessed;
            TaxiPolice.Caught += OnCaught;
            TaxiPolice.StarsChanged += OnStarsChanged;

            // Rush hour, a concert, a police crackdown or a tourist tour now and then
            events = TaxiCityEvents.Create(gameController, session);

            hud = TaxiShiftHUD.Create(gameController, this);

            ECCHintBanner.Show("Icons/clock", ECCCarTheme.CandyBlue, "شیفت شروع شد!", "مسافرها رو سوار کن؛ هر مسافر وقت شیفت رو بیشتر می‌کنه");
        }

        void OnDestroy()
        {
            TaxiSession.Delivered -= OnDelivered;
            TaxiSession.AcceptedGaveUp -= OnAcceptedGaveUp;
            TaxiPolice.Witnessed -= OnWitnessed;
            TaxiPolice.Caught -= OnCaught;
            TaxiPolice.StarsChanged -= OnStarsChanged;
        }

        void OnDelivered(TaxiCab cab, TaxiPassenger passenger, int fare, int rating, int dropQuality)
        {
            if (cab.IsPlayer == false || ended) return;

            float bonus = timePerDelivery + rating * timePerStar + (passenger.kind == TaxiPassengerKind.Vip ? vipTimeBonus : 0);

            TimeLeft = Mathf.Min(maxTime, TimeLeft + bonus);

            if (session) ECCMissions.Report(ECCMissionType.DeliverInOneShift, session.PlayerDeliveries);

            lowTimeWarned = false;

            if (hud) hud.Punch("+" + ECCUIKit.PersianDigits(Mathf.RoundToInt(bonus)) + " ثانیه");

            // The passengers let down: a hurry passenger who arrived late, a follow ride whose car got away
            if (passenger.kind == TaxiPassengerKind.Hurry && passenger.IsLate) Strike("مسافر عجول دیر رسید");
            else if (passenger.followLost) Strike("ماشینی که باید تعقیبش می‌کردی رو گم کردی");

            if (ended || offerOpen) return;

            // The taxi company watches the last passengers' ratings
            TaxiShiftEnd fired = Loss.AddRating(rating);

            if (fired != TaxiShiftEnd.None)
            {
                EndShift(fired);
                return;
            }

            if (Loss.RatingInDanger)
            {
                if (ratingWarned == false)
                {
                    ratingWarned = true;
                    ECCHintBanner.Show("Icons/star", ECCCarTheme.CandyOrange, "شرکت از کارت راضی نیست!", "اگه مسافرها باز امتیاز کم بدن، اخراج می‌شی", 2.4f, ECCHintBanner.Kind.Urgent);
                }
            }
            else ratingWarned = false;
        }

        // ----- The loss rules -----

        void OnAcceptedGaveUp(TaxiPassenger passenger)
        {
            Strike("مسافری که قبول کرده بودی منتظر موند و رفت");
        }

        void Strike(string reason)
        {
            if (ended || offerOpen || IsPlaying == false) return;

            TaxiShiftEnd end = Loss.AddStrike(reason);

            if (hud) hud.Flash(TaxiShiftHUD.Chip.Strikes);

            if (end != TaxiShiftEnd.None)
            {
                EndShift(end);
                return;
            }

            ECCHintBanner.Show("Icons/close", ECCRuntimeUI.BadColor, "خطا " + ECCUIKit.PersianDigits(Loss.Strikes) + " از " + ECCUIKit.PersianDigits(lossRules.maxStrikes) + "!", reason, 2.4f, ECCHintBanner.Kind.Urgent);
        }

        void OnWitnessed(TaxiViolation violation)
        {
            if (ended || offerOpen || IsPlaying == false) return;

            TaxiShiftEnd end = Loss.AddViolation(violation);

            if (hud) hud.Flash(TaxiShiftHUD.Chip.License);

            if (end != TaxiShiftEnd.None)
            {
                EndShift(end);
                return;
            }

            if (Loss.LicenseInDanger)
            {
                if (licenseWarned == false)
                {
                    licenseWarned = true;
                    ECCHintBanner.Show("Icons/shield", ECCRuntimeUI.BadColor, "گواهینامه‌ات در خطره!", ECCUIKit.PersianDigits(Loss.LicensePoints) + " از " + ECCUIKit.PersianDigits(lossRules.licenseMax) + " نمره‌ی منفی؛ تمیز رانندگی کن", 2.4f, ECCHintBanner.Kind.Urgent);
                }
            }
            else licenseWarned = false;
        }

        void OnCaught(int paid, int stars)
        {
            if (ended || offerOpen || IsPlaying == false) return;

            TaxiShiftEnd end = Loss.CheckArrest(stars);

            if (end != TaxiShiftEnd.None) EndShift(end);
        }

        void OnStarsChanged(int stars)
        {
            if (ended || offerOpen) return;

            if (stars >= lossRules.arrestStars)
            {
                if (arrestWarned == false)
                {
                    arrestWarned = true;
                    ECCHintBanner.Show("Icons/lock", ECCRuntimeUI.BadColor, "اگه الان بگیرنت، شیفت تمومه!", "با " + ECCUIKit.PersianDigits(lossRules.arrestStars) + " ستاره نایست؛ از پلیس دور شو", 2.4f, ECCHintBanner.Kind.Urgent);
                }
            }
            else arrestWarned = false;
        }

        void CheckDebt()
        {
            TaxiShiftEnd end = Loss.CheckDebt(Fined, Earned);

            if (end != TaxiShiftEnd.None)
            {
                EndShift(end);
                return;
            }

            if (Debt >= lossRules.bankruptDebt / 2)
            {
                if (debtWarned == false)
                {
                    debtWarned = true;
                    ECCHintBanner.Show("Icons/target", ECCRuntimeUI.BadColor, "داری ورشکست می‌شی!", "جریمه‌هات از کرایه‌هات بیشتر شده؛ یه مسافر برسون", 2.4f, ECCHintBanner.Kind.Urgent);
                }
            }
            else debtWarned = false;
        }

        /// <summary>
        /// A loss rule ended the shift: once per shift a rewarded video can take it back ( the game is frozen meanwhile ),
        /// otherwise the shift ends with the reason on the result screen
        /// </summary>
        void EndShift(TaxiShiftEnd reason)
        {
            if (ended || offerOpen) return;

            if (secondChanceUsed || reason == TaxiShiftEnd.Wrecked)
            {
                FinishShift(reason);
                return;
            }

            offerOpen = true;
            secondChanceUsed = true;

            if (session && session.Player) session.Player.car.throttle = 0;

            Time.timeScale = 0;

            ECCContinueOfferUI.Show(new ECCContinueOfferUI.Options
            {
                title = TaxiShiftLoss.GetTitle(reason),
                reason = Loss.Describe(reason, Fined, Earned),
                videoLabel = Loss.SecondChanceLabel(reason),
                videoTag = "فرصت دوباره",
                placement = "shift_continue",
                coinPrice = 0,
                decisionTime = 8,
                onVideoRewarded = delegate { SecondChance(reason); },
                onDeclined = delegate
                {
                    offerOpen = false;
                    Time.timeScale = 1;
                    FinishShift(reason);
                },
            });
        }

        /// <summary>
        /// After a verified rewarded video only: the shift goes on without what ended it
        /// </summary>
        void SecondChance(TaxiShiftEnd reason)
        {
            offerOpen = false;
            Time.timeScale = 1;

            if (ended) return;

            Loss.Forgive(reason, Fined, Earned);

            if (reason == TaxiShiftEnd.TimeUp)
            {
                TimeLeft = Mathf.Min(maxTime, Mathf.Max(0, TimeLeft) + lossRules.secondChanceTime);
                lowTimeWarned = false;
            }

            ECCCar player = gameController.playerObject;

            if (player) player.invulnerableTime = Mathf.Max(player.invulnerableTime, 3);

            licenseWarned = ratingWarned = debtWarned = arrestWarned = false;

            ECCHintBanner.Show("Icons/play", ECCRuntimeUI.GoodColor, "شیفت ادامه داره!", "این بار دیگه فرصت دوباره نداری", 2.2f, ECCHintBanner.Kind.Urgent);
        }

        void FinishShift(TaxiShiftEnd reason)
        {
            if (ended) return;

            ended = true;
            EndReason = reason;

            if (session && session.Player) session.Player.car.throttle = 0;

            gameController.Fail();
        }

        public override void OnGameOver()
        {
            ended = true;

            // Not ended by a loss rule: the taxi was wrecked ( or the clock ran out )
            if (EndReason == TaxiShiftEnd.None) EndReason = gameController.playerObject && gameController.playerObject.health <= 0 ? TaxiShiftEnd.Wrecked : TaxiShiftEnd.TimeUp;

            if (hud) hud.Hide();
            if (TaxiHUD.Instance) TaxiHUD.Instance.Hide();
        }

        public override bool ShowsOwnResultScreen
        {
            get { return true; }
        }

        /// <summary>
        /// The endless mode result screen: money earned, record, passengers and rating
        /// </summary>
        public override void ShowResultScreen(bool victory)
        {
            int score = gameController.score;

            bool newRecord = score > gameController.highScore;

            if (newRecord)
            {
                gameController.highScore = score;
                PlayerPrefs.SetInt(gameController.HighScoreKey, score);
                PlayerPrefs.Save();
            }

            ECCEndlessResultUI.Show(gameController, score, gameController.highScore, newRecord, WantedLevel, EndReason, Loss != null ? Loss.Describe(EndReason, Fined, Earned) : string.Empty);

            // Freeze the game behind the result screen
            Time.timeScale = 0;
        }

        void Update()
        {
            if (IsPlaying == false || ended || offerOpen || session == null) return;

            Elapsed += Time.deltaTime;
            TimeLeft -= Time.deltaTime;

            Loss.Tick(Time.deltaTime);

            CheckDebt();

            if (ended || offerOpen) return;

            // One more rival now and then; the passengers get more demanding
            int rivals = Mathf.Min(maxRivals, startRivals + Mathf.FloorToInt(Elapsed / rivalInterval));

            if (rivals != rivalsJoined)
            {
                rivalsJoined = rivals;

                ECCHintBanner.Show("Icons/target", ECCCarTheme.CandyRed, "یه تاکسی رقیب دیگه اومد!", "حالا " + ECCUIKit.PersianDigits(rivals) + " تاکسی رقیب توی شهرن", 2, ECCHintBanner.Kind.Minor);
            }

            TaxiRules rules = ShiftRules(Elapsed, rivals, VipInterval);

            if (events) events.ModifyWeights(rules.kindWeights);

            session.rules.kindWeights = rules.kindWeights;
            session.SetRivalCount(rivals);

            if (lowTimeWarned == false && TimeLeft <= 15)
            {
                lowTimeWarned = true;

                ECCHintBanner.Show("Icons/clock", ECCCarTheme.CandyOrange, "شیفت داره تموم می‌شه!", "زود یه مسافر برسون تا وقت بیشتری بگیری", 2.2f, ECCHintBanner.Kind.Urgent);
            }

            if (TimeLeft <= 0)
            {
                TimeLeft = 0;

                // The second chance ( +30 seconds, once per shift ) or the end of the shift
                EndShift(TaxiShiftEnd.TimeUp);
            }
        }
    }
}

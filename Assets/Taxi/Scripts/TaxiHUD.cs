using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EndlessCarChase
{
    /// <summary>
    /// The taxi HUD ( built in code, Persian, right to left ):
    /// - the pedals on both sides of the steering wheel ( brake left, gas right ) and the horn in the bottom right corner
    /// - the guide arrow around the screen center, towards the next passenger or the destination
    /// - the ride card: the passengers on board, the distance to the destination, the hurry timer, the rating so far,
    ///   and the bar that fills while a passenger gets in
    /// - the scoreboard of the taxis ( top left ) and the police panel ( top right: wanted stars, the fine, cooling )
    /// - messages for fares, violations, the police, the VIP and stolen passengers
    /// </summary>
    public class TaxiHUD : MonoBehaviour
    {
        public static TaxiHUD Instance { get; private set; }

        static readonly Color PanelColor = new Color(0.06f, 0.05f, 0.14f, 0.78f);
        static readonly Color BrakeColor = new Color(0.9f, 0.18f, 0.16f);
        static readonly Color StarOn = new Color(1, 0.8f, 0.15f);
        static readonly Color StarOff = new Color(1, 1, 1, 0.18f);

        ECCGameController gameController;
        TaxiSession session;
        Canvas canvas;
        RectTransform safe;

        static readonly Color GasColor = new Color(0.2f, 0.66f, 0.3f);
        static readonly Vector2 BrakePedalSize = new Vector2(108, 150);
        static readonly Vector2 GasPedalSize = new Vector2(86, 172);

        // Where the ride card and its hint stand when nothing pushes them up
        const float RideCardY = 315;
        const float RideHintY = 390;

        Image brakeFace;
        RectTransform brakeRoot;
        Image gasFace;
        RectTransform gasRoot;
        RectTransform steeringWheel;
        Vector4 placedFor = new Vector4(-1, -1, -1, -1);
        Image hornFace;

        RectTransform arrowBadge;
        RectTransform arrowChevron;
        Image arrowRing;
        Text arrowText;

        RectTransform rideCard;
        Text rideTitle;
        Text rideDetail;
        Image boardBack;
        Image boardFill;
        Text hintText;

        RectTransform board;
        readonly List<Text> boardRows = new List<Text>();
        readonly List<Image> boardDots = new List<Image>();

        static readonly Color PoliceCalmColor = new Color(0.06f, 0.05f, 0.14f, 0.6f);
        static readonly Color PoliceFinedColor = new Color(0.3f, 0.18f, 0.04f, 0.8f);
        static readonly Color PoliceChasedColor = new Color(0.25f, 0.03f, 0.05f, 0.85f);
        static readonly Color CleanColor = new Color(0.3f, 0.85f, 0.4f);

        RectTransform policePanel;
        Image policeBack;
        Text policeTitle;
        int shownRecord = -1;
        readonly List<Image> stars = new List<Image>();
        Text fineText;
        Image catchBack;
        Image catchFill;

        public static TaxiHUD Create(ECCGameController controller, TaxiSession session)
        {
            if (Instance) return Instance;

            GameObject holder = new GameObject("TaxiHUD");
            TaxiHUD hud = holder.AddComponent<TaxiHUD>();
            hud.gameController = controller;
            hud.session = session;
            hud.Build();

            Instance = hud;

            return hud;
        }

        void OnEnable()
        {
            TaxiSession.Delivered += OnDelivered;
            TaxiSession.PickedUp += OnPickedUp;
            TaxiSession.VipAppeared += OnVip;
            TaxiPolice.ViolationCommitted += OnViolation;
            TaxiPolice.Warned += OnWarned;
            TaxiPolice.Ticketed += OnTicketed;
            TaxiPolice.PullOverStarted += OnPullOverStarted;
            TaxiPolice.PullOverDefied += OnPullOverDefied;
            TaxiPolice.Caught += OnCaught;
            TaxiPolice.Escaped += OnEscaped;
            TaxiPolice.StarsChanged += OnStarsChanged;
            TaxiSession.DriverRankUp += OnRankUp;
            TaxiSession.AcceptedGaveUp += OnAcceptedGaveUp;
            TaxiSession.SharedRideStarted += OnSharedRide;
        }

        void OnDisable()
        {
            TaxiSession.Delivered -= OnDelivered;
            TaxiSession.PickedUp -= OnPickedUp;
            TaxiSession.VipAppeared -= OnVip;
            TaxiPolice.ViolationCommitted -= OnViolation;
            TaxiPolice.Warned -= OnWarned;
            TaxiPolice.Ticketed -= OnTicketed;
            TaxiPolice.PullOverStarted -= OnPullOverStarted;
            TaxiPolice.PullOverDefied -= OnPullOverDefied;
            TaxiPolice.Caught -= OnCaught;
            TaxiPolice.Escaped -= OnEscaped;
            TaxiPolice.StarsChanged -= OnStarsChanged;
            TaxiSession.DriverRankUp -= OnRankUp;
            TaxiSession.AcceptedGaveUp -= OnAcceptedGaveUp;
            TaxiSession.SharedRideStarted -= OnSharedRide;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;

            if (canvas) Destroy(canvas.gameObject);
        }

        public void Hide()
        {
            if (canvas) canvas.gameObject.SetActive(false);
        }

        static string Digits(int value)
        {
            return ECCUIKit.PersianDigits(value);
        }

        // ----- Building -----

        void Build()
        {
            safe = ECCUIKit.CreateSafeCanvas("CanvasTaxiHUD", 45, out canvas);

            BuildBrake();
            BuildArrow();
            BuildRideCard();
            BuildBoard();
            BuildPolice();
            BuildTicket();

            // The ride request phone ( the shift )
            if (session.rules.rideRequests) TaxiRideRequestsUI.Create(safe, session);

            PlacePedals(true);
        }

        /// <summary>
        /// One pedal: a tall rounded plate with grip ridges and its name. It reports while it is held down
        /// </summary>
        RectTransform BuildPedal(string name, string label, Vector2 size, Color color, out Image face, System.Action<bool> onChanged)
        {
            Vector2 center = new Vector2(0.5f, 0.5f);

            RectTransform root = ECCRuntimeUI.CreateRect(name, safe, center, Vector2.zero, size);

            Image shade = ECCRuntimeUI.CreateImage("Shade", root, center, new Vector2(0, -8), size, Color.Lerp(color, Color.black, 0.6f));
            shade.raycastTarget = false;
            ECCCarTheme.Round(shade);

            face = ECCRuntimeUI.CreateImage("Face", root, center, Vector2.zero, size, color);
            ECCCarTheme.Round(face);

            // The grip ridges of a metal pedal
            for (int index = 0; index < 4; index++)
            {
                Image ridge = ECCRuntimeUI.CreateImage("Ridge" + index, root, center, new Vector2(0, size.y * 0.3f - index * size.y * 0.12f), new Vector2(size.x * 0.62f, 6), new Color(0, 0, 0, 0.22f));
                ridge.raycastTarget = false;
            }

            Text text = ECCRuntimeUI.CreateText("Label", root, label, 32, center, new Vector2(0, -size.y * 0.3f), new Vector2(size.x, 44), Color.white);
            text.raycastTarget = false;

            Shadow shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0, -2);

            TaxiHoldButton hold = face.gameObject.AddComponent<TaxiHoldButton>();
            hold.onChanged = onChanged;

            return root;
        }

        void BuildBrake()
        {
            Vector2 bottomRight = new Vector2(1, 0);
            Vector2 center = new Vector2(0.5f, 0.5f);

            // The brake pedal left of the steering wheel ( wider, as in a car ), the gas pedal right of it
            brakeRoot = BuildPedal("BrakePedal", "ترمز", BrakePedalSize, BrakeColor, out brakeFace, pressed =>
            {
                if (TaxiDriver.Instance) TaxiDriver.Instance.brakeButton = pressed;
            });

            gasRoot = BuildPedal("GasPedal", "گاز", GasPedalSize, GasColor, out gasFace, pressed =>
            {
                if (TaxiDriver.Instance) TaxiDriver.Instance.gasButton = pressed;
            });

            // The horn, in the bottom right corner
            const float hornSize = 88;

            RectTransform horn = ECCRuntimeUI.CreateRect("Horn", safe, bottomRight, new Vector2(-62, 70), new Vector2(hornSize, hornSize));

            ECCUIKit.CreateCircle("Shade", horn, center, new Vector2(0, -6), hornSize, new Color(0.45f, 0.35f, 0.02f, 1));
            hornFace = ECCUIKit.CreateCircle("Face", horn, center, Vector2.zero, hornSize, TaxiColors.PlayerYellow);

            Text hornLabel = ECCRuntimeUI.CreateText("Label", horn, "بوق", 28, center, new Vector2(0, 2), new Vector2(hornSize, 40), new Color(0.2f, 0.12f, 0));
            hornLabel.raycastTarget = false;

            TaxiHoldButton hornButton = hornFace.gameObject.AddComponent<TaxiHoldButton>();
            hornButton.onChanged = pressed =>
            {
                if (pressed && TaxiDriver.Instance) TaxiDriver.Instance.Honk();
            };
        }

        /// <summary>
        /// Puts the pedals on both sides of the steering wheel ( it is on its own canvas, scaled to the screen height,
        /// so its place on this canvas depends on the screen ), and the ride card above it. Only moves things when the
        /// wheel moved on the screen
        /// </summary>
        void PlacePedals(bool force)
        {
            if (brakeRoot == null || gasRoot == null || canvas == null) return;

            Vector2 wheelCenter;
            float wheelRadius;

            RectTransform wheel = SteeringWheelRect();

            if (wheel && wheel.gameObject.activeInHierarchy)
            {
                Vector2 screenPoint = RectTransformUtility.WorldToScreenPoint(null, wheel.position);
                float screenRadius = wheel.rect.width * 0.5f * Mathf.Abs(wheel.lossyScale.x);

                Vector4 key = new Vector4(screenPoint.x, screenPoint.y, screenRadius, Screen.width + Screen.height * 10000f);

                if (force == false && key == placedFor) return;

                placedFor = key;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screenPoint, null, out wheelCenter) == false) return;

                wheelRadius = screenRadius / Mathf.Max(0.01f, Mathf.Abs(safe.lossyScale.x));
            }
            else
            {
                // No steering wheel on screen ( a keyboard ): the pedals stand at the bottom middle
                if (force == false && placedFor == Vector4.zero) return;

                placedFor = Vector4.zero;

                wheelCenter = new Vector2(0, -safe.rect.height * 0.5f + 210);
                wheelRadius = 110;
            }

            const float gap = 10;

            float halfWidth = safe.rect.width * 0.5f;

            float brakeX = Mathf.Max(-halfWidth + BrakePedalSize.x * 0.5f + 6, wheelCenter.x - wheelRadius - gap - BrakePedalSize.x * 0.5f);
            float gasX = Mathf.Min(halfWidth - GasPedalSize.x * 0.5f - 6, wheelCenter.x + wheelRadius + gap + GasPedalSize.x * 0.5f);

            brakeRoot.localPosition = new Vector3(brakeX, wheelCenter.y - 6, 0);
            gasRoot.localPosition = new Vector3(gasX, wheelCenter.y + 4, 0);

            // The ride card and its hint stay above the wheel and the pedals
            float top = wheelCenter.y + Mathf.Max(wheelRadius, GasPedalSize.y * 0.5f + 4) + safe.rect.height * 0.5f;

            if (rideCard) rideCard.anchoredPosition = new Vector2(rideCard.anchoredPosition.x, Mathf.Max(RideCardY, top + 70));
            if (hintText) hintText.rectTransform.anchoredPosition = new Vector2(hintText.rectTransform.anchoredPosition.x, Mathf.Max(RideHintY, top + 145));
        }

        RectTransform SteeringWheelRect()
        {
            if (steeringWheel == null && gameController && gameController.steeringWheel)
            {
                Transform wheel = gameController.steeringWheel.transform.Find("Wheel");

                steeringWheel = (wheel ? wheel : gameController.steeringWheel.transform) as RectTransform;
            }

            return steeringWheel;
        }

        void BuildArrow()
        {
            Vector2 center = new Vector2(0.5f, 0.5f);

            arrowBadge = ECCRuntimeUI.CreateRect("GuideArrow", canvas.transform, center, Vector2.zero, new Vector2(96, 96));

            Image disc = ECCUIKit.CreateCircle("Disc", arrowBadge, center, Vector2.zero, 90, new Color(0.05f, 0.05f, 0.12f, 0.7f));
            disc.raycastTarget = false;

            arrowRing = ECCRuntimeUI.CreateImage("Ring", arrowBadge, center, Vector2.zero, new Vector2(96, 96), Color.white);
            arrowRing.sprite = ECCCarTheme.Icon("Icons/ring");
            arrowRing.raycastTarget = false;

            Image chevron = ECCRuntimeUI.CreateImage("Chevron", arrowBadge, center, Vector2.zero, new Vector2(52, 52), Color.white);
            chevron.sprite = ECCCarTheme.Icon("Icons/chevron");
            chevron.raycastTarget = false;
            arrowChevron = chevron.rectTransform;

            arrowText = ECCRuntimeUI.CreateText("Distance", arrowBadge, string.Empty, 20, center, new Vector2(0, -66), new Vector2(170, 28), Color.white);
            arrowText.raycastTarget = false;
        }

        void BuildRideCard()
        {
            Vector2 bottom = new Vector2(0.5f, 0);
            Vector2 center = new Vector2(0.5f, 0.5f);

            rideCard = ECCRuntimeUI.CreateRect("RideCard", safe, bottom, new Vector2(-60, 315), new Vector2(460, 104));

            Image back = ECCRuntimeUI.CreateImage("Back", rideCard, center, Vector2.zero, new Vector2(460, 104), PanelColor);
            back.raycastTarget = false;
            ECCCarTheme.Round(back);

            rideTitle = ECCRuntimeUI.CreateText("Title", rideCard, string.Empty, 26, center, new Vector2(0, 24), new Vector2(440, 36), Color.white);
            rideDetail = ECCRuntimeUI.CreateText("Detail", rideCard, string.Empty, 21, center, new Vector2(0, -12), new Vector2(440, 30), new Color(1, 1, 1, 0.85f));

            boardBack = ECCRuntimeUI.CreateImage("BoardBar", rideCard, center, new Vector2(0, -40), new Vector2(380, 10), new Color(1, 1, 1, 0.15f));
            boardFill = ECCRuntimeUI.CreateImage("Fill", boardBack.transform, new Vector2(0, 0.5f), Vector2.zero, new Vector2(380, 10), ECCRuntimeUI.GoodColor);
            boardFill.rectTransform.pivot = new Vector2(0, 0.5f);

            hintText = ECCRuntimeUI.CreateText("Hint", safe, string.Empty, 24, bottom, new Vector2(-60, 390), new Vector2(560, 34), Color.white);
            hintText.raycastTarget = false;

            Shadow shadow = hintText.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(0, -2);
        }

        void BuildBoard()
        {
            Vector2 topLeft = new Vector2(0, 1);

            board = ECCRuntimeUI.CreateRect("Scoreboard", safe, topLeft, new Vector2(130, -190), new Vector2(230, 40));

            ECCRuntimeUI.CreateText("Title", board, "مسافرها", 20, new Vector2(0.5f, 1), new Vector2(0, 0), new Vector2(230, 28), new Color(1, 1, 1, 0.8f));
        }

        void EnsureRows(int count)
        {
            Vector2 top = new Vector2(0.5f, 1);

            while (boardRows.Count < count)
            {
                int row = boardRows.Count;

                Image back = ECCRuntimeUI.CreateImage("Row" + row, board, top, new Vector2(0, -36 - row * 38), new Vector2(230, 34), PanelColor);
                back.raycastTarget = false;
                ECCCarTheme.Round(back);

                Image dot = ECCUIKit.CreateCircle("Dot", back.transform, new Vector2(1, 0.5f), new Vector2(-20, 0), 20, Color.white);
                boardDots.Add(dot);

                Text text = ECCRuntimeUI.CreateText("Text", back.transform, string.Empty, 20, new Vector2(0.5f, 0.5f), new Vector2(-12, 0), new Vector2(190, 30), Color.white);
                boardRows.Add(text);
            }
        }

        void BuildPolice()
        {
            Vector2 topRight = new Vector2(1, 1);
            Vector2 top = new Vector2(0.5f, 1);

            // The wanted level, always on screen while driving: «سطح خلاف», five stars, what the police are doing,
            // and a bar: red while they are catching the taxi, green while clean driving makes them give up
            policePanel = ECCRuntimeUI.CreateRect("Police", safe, topRight, new Vector2(-130, -240), new Vector2(230, 116));

            policeBack = ECCRuntimeUI.CreateImage("Back", policePanel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(230, 116), PoliceCalmColor);
            policeBack.raycastTarget = false;
            ECCCarTheme.Round(policeBack);

            policeTitle = ECCRuntimeUI.CreateText("Title", policePanel, "سطح خلاف", 17, top, new Vector2(0, -15), new Vector2(224, 24), new Color(1, 1, 1, 0.75f));
            policeTitle.raycastTarget = false;

            for (int index = 0; index < 5; index++)
            {
                // Right to left: the first star is the rightmost
                Image star = ECCCarTheme.CreateIcon("Star" + index, policePanel, "Icons/star", top, new Vector2((2 - index) * 38, -43), 32, StarOff);
                star.raycastTarget = false;
                stars.Add(star);
            }

            fineText = ECCRuntimeUI.CreateText("Status", policePanel, string.Empty, 17, top, new Vector2(0, -77), new Vector2(224, 26), Color.white);
            fineText.raycastTarget = false;

            catchBack = ECCRuntimeUI.CreateImage("Bar", policePanel, top, new Vector2(0, -102), new Vector2(200, 8), new Color(1, 1, 1, 0.15f));
            catchBack.raycastTarget = false;

            // Fills from the right ( Persian reading order )
            catchFill = ECCRuntimeUI.CreateImage("Fill", catchBack.transform, new Vector2(1, 0.5f), Vector2.zero, new Vector2(200, 8), CleanColor);
            catchFill.rectTransform.pivot = new Vector2(1, 0.5f);
            catchFill.raycastTarget = false;
        }

        // ----- Updating -----

        void Update()
        {
            if (gameController == null || session == null) return;

            bool playing = gameController.gameStarted && gameController.isGameOver == false;

            if (canvas) canvas.gameObject.SetActive(playing);

            if (playing == false) return;

            TaxiDriver driver = TaxiDriver.Instance;

            PlacePedals(false);
            UpdateBrake(driver);
            UpdateArrow(driver);
            UpdateRide(driver);
            UpdateBoard();
            UpdatePolice();
            UpdateTicket();
        }

        void UpdateBrake(TaxiDriver driver)
        {
            bool braking = driver && driver.IsBraking;
            bool gassing = driver && driver.IsGassing && braking == false;

            // A held pedal is pushed down ( squashed from the top ) and lighter
            brakeRoot.localScale = braking ? new Vector3(0.96f, 0.88f, 1) : Vector3.one;
            brakeFace.color = braking ? Color.Lerp(BrakeColor, Color.white, 0.25f) : BrakeColor;

            gasRoot.localScale = gassing ? new Vector3(0.96f, 0.88f, 1) : Vector3.one;
            gasFace.color = gassing ? Color.Lerp(GasColor, Color.white, 0.25f) : GasColor;

            // The brake pedal pulses near a destination ring ( the taxi stops for waiting passengers by itself )
            bool near = driver && braking == false && (NearRing(driver) || (TaxiPolice.Instance && TaxiPolice.Instance.PullingOver));

            if (near) brakeRoot.localScale = Vector3.one * (1 + Mathf.Abs(Mathf.Sin(Time.time * 7)) * 0.08f);

            hornFace.color = driver && driver.CanHonk ? TaxiColors.PlayerYellow : new Color(0.6f, 0.5f, 0.2f);
        }

        static bool SharedNearby(TaxiDriver driver)
        {
            Vector3 position = driver.car.transform.position;

            foreach (TaxiPassenger passenger in TaxiPassenger.All)
            {
                if (passenger && passenger.IsWaiting && ECCRuntimeVisuals.FlatDistance(position, passenger.pickup.zone) < 45 && TaxiSharedRide.FitsRiding(driver, passenger)) return true;
            }

            return false;
        }

        static bool NearRing(TaxiDriver driver)
        {
            Vector3 position = driver.car.transform.position;

            foreach (TaxiPassenger passenger in driver.riding)
            {
                if (passenger && passenger.dropoffHidden == false && ECCRuntimeVisuals.FlatDistance(position, passenger.dropoff.zone) < 14) return true;
            }

            return false;
        }

        void UpdateArrow(TaxiDriver driver)
        {
            Vector3 target;
            Color color;
            bool destination;

            Camera view = Camera.main;

            if (driver == null || view == null || driver.GetGuide(out target, out color, out destination) == false)
            {
                arrowBadge.gameObject.SetActive(false);
                return;
            }

            float distance = ECCRuntimeVisuals.FlatDistance(driver.car.transform.position, target);

            // Close by the ring itself is easy to see
            if (distance < 12)
            {
                arrowBadge.gameObject.SetActive(false);
                return;
            }

            arrowBadge.gameObject.SetActive(true);

            // The chase camera turns with the car: the direction on the screen comes from the camera's heading
            // ( a screen projection is wrong for a target behind the camera )
            Vector3 offset = target - driver.car.transform.position;
            offset.y = 0;

            Vector2 direction = ECCCameraFraming.ScreenDirection(view, offset);

            if (direction.sqrMagnitude < 0.01f) direction = Vector2.up;

            direction.Normalize();

            float radius = 210 + Mathf.Sin(Time.time * 6) * 8;

            arrowBadge.anchoredPosition = direction * radius;
            arrowChevron.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90);

            arrowRing.color = color;

            bool following = destination && driver.riding.Exists(passenger => passenger && passenger.dropoffHidden);

            Vector3 stop;
            bool stopping = TaxiWishes.Instance && TaxiWishes.Instance.GetStop(out stop);

            ECCRuntimeUI.SetText(arrowText, (stopping ? "توقف " : (following ? "ماشین " : (destination ? "مقصد " : "مسافر "))) + Digits(Mathf.RoundToInt(distance)) + " متر");
        }

        void UpdateRide(TaxiDriver driver)
        {
            string hint = string.Empty;

            if (driver == null)
            {
                rideCard.gameObject.SetActive(false);
                ECCRuntimeUI.SetText(hintText, hint);
                return;
            }

            // The bar fills while the taxi stands in a ring
            float fill = 0;

            TaxiPassenger inReach = driver.FreeSeats > 0 ? driver.WaitingPassengerInReach() : null;

            if (inReach && inReach.Seats <= driver.FreeSeats) fill = Mathf.Clamp01(driver.StoppedTime / TaxiCab.PickupHold);

            foreach (TaxiPassenger passenger in driver.riding)
            {
                if (passenger && passenger.dropoffHidden == false && ECCRuntimeVisuals.FlatDistance(driver.car.transform.position, passenger.dropoff.zone) <= driver.ZoneReach) fill = Mathf.Max(fill, Mathf.Clamp01(driver.StoppedTime / TaxiCab.DropHold));
            }

            if (driver.IsBoarding) fill = 1;

            boardBack.gameObject.SetActive(fill > 0);
            boardFill.rectTransform.sizeDelta = new Vector2(380 * fill, 10);

            if (driver.riding.Count == 0)
            {
                rideCard.gameObject.SetActive(driver.IsBoarding || fill > 0);

                ECCRuntimeUI.SetText(rideTitle, driver.IsBoarding ? "مسافر داره سوار می‌شه..." : (driver.IsAutoStopping ? "تاکسی برای مسافر وایمیسه..." : "وایسا تا مسافر سوار بشه"));
                ECCRuntimeUI.SetText(rideDetail, string.Empty);

                if (inReach && inReach.Seats > driver.FreeSeats) hint = "این مسافرها جا نمی‌شن؛ ماشین بزرگ‌تر لازمه";
                else if (inReach && driver.IsAutoStopping == false && driver.IsBraking == false && driver.car.CurrentSpeed > TaxiCab.StopSpeed) hint = "ترمز کن و توی دایره وایسا";

                ECCRuntimeUI.SetText(hintText, hint);

                return;
            }

            rideCard.gameObject.SetActive(true);

            TaxiPassenger first = driver.riding[0];

            if (first == null) return;

            string title = TaxiPassenger.GetName(first.kind);

            if (driver.riding.Count > 1) title += " و " + Digits(driver.riding.Count - 1) + " مسافر دیگه";

            if (first.shared) title += " · اشتراکی";

            int rating = Mathf.Clamp(TaxiPassenger.Rate(first.kind, first.bumps, first.IsLate, first.pickupQuality, 2) + first.WishStars, 1, 5);

            title += "  ·  " + Digits(rating) + " ستاره";

            ECCRuntimeUI.SetText(rideTitle, title);

            string detail = "مقصد: " + Digits(Mathf.RoundToInt(ECCRuntimeVisuals.FlatDistance(driver.car.transform.position, first.dropoff.zone))) + " متر";

            TaxiFollowRide follow = first.dropoffHidden ? TaxiFollowRide.For(first) : null;

            if (follow) detail = "فاصله تا ماشین: " + Digits(Mathf.RoundToInt(follow.Distance)) + " متر";

            if (first.rideLimit > 0) detail += first.IsLate ? "  ·  دیر شد!" : "  ·  وقت: " + Digits(Mathf.CeilToInt(first.RideTimeLeft)) + " ثانیه";

            if (driver.FreeSeats > 0) detail += "  ·  جای خالی: " + Digits(driver.FreeSeats);

            ECCRuntimeUI.SetText(rideDetail, detail);

            TaxiPassenger wishing = TaxiWishes.Instance ? TaxiWishes.Instance.Current : null;

            if (wishing && wishing.wish != null)
            {
                hint = "«" + TaxiWish.Quote(wishing.wish.type, wishing.kind) + "» " + Digits(Mathf.CeilToInt(Mathf.Max(0, wishing.wish.timeLeft))) + " ثانیه";

                if (wishing.wish.type == TaxiWishType.Gentle && driver.car.throttle > TaxiWish.GentleThrottle) hint = "تندی! ترمز رو کم‌کم بگیر";
            }
            else if (follow && follow.IsLeading)
            {
                float gap = follow.Distance;

                if (follow.tracker.IsTooClose(gap)) hint = "زیادی نزدیکی! یه کم فاصله بگیر";
                else if (follow.tracker.FarTime > 0) hint = "داری گمش می‌کنی! " + Digits(Mathf.CeilToInt(follow.tracker.LoseTimeLeft)) + " ثانیه";
                else if (follow.tracker.IsTooFar(gap)) hint = "داره دور می‌شه؛ تندتر برو";
                else hint = "خوبه؛ همین فاصله رو نگه دار";
            }
            else if (first.kind == TaxiPassengerKind.Grumpy) hint = "مسافر بدخلقه؛ آروم رانندگی کن";
            else if (first.IsLate == false && first.rideLimit > 0 && first.RideTimeLeft < 10) hint = "عجله کن، مسافر دیرش شده!";

            // A free seat and a passenger close by who goes the same way
            if (string.IsNullOrEmpty(hint) && driver.FreeSeats > 0 && SharedNearby(driver)) hint = "یه مسافر هم‌مسیر این نزدیکیه؛ سفر اشتراکی!";

            ECCRuntimeUI.SetText(hintText, hint);
        }

        readonly List<TaxiCab> sorted = new List<TaxiCab>();

        void UpdateBoard()
        {
            sorted.Clear();

            if (session.Player) sorted.Add(session.Player);

            foreach (TaxiRival rival in session.Rivals)
            {
                if (rival) sorted.Add(rival);
            }

            board.gameObject.SetActive(sorted.Count > 1);

            if (sorted.Count <= 1) return;

            // The player first on a tie
            sorted.Sort((a, b) => b.delivered != a.delivered ? b.delivered.CompareTo(a.delivered) : (a.IsPlayer ? -1 : (b.IsPlayer ? 1 : 0)));

            EnsureRows(sorted.Count);

            for (int index = 0; index < boardRows.Count; index++)
            {
                bool used = index < sorted.Count;

                boardRows[index].transform.parent.gameObject.SetActive(used);

                if (used == false) continue;

                TaxiCab cab = sorted[index];

                boardDots[index].color = cab.color;

                ECCRuntimeUI.SetText(boardRows[index], cab.displayName + ": " + Digits(cab.delivered));

                boardRows[index].color = cab.IsPlayer ? TaxiColors.PlayerYellow : Color.white;
            }
        }

        void UpdatePolice()
        {
            TaxiPolice police = TaxiPolice.Instance;

            // Modes without the police have no wanted level
            policePanel.gameObject.SetActive(police);

            if (police == null) return;

            int lit = police.Stars;
            bool wanted = lit > 0 || police.PendingFine > 0;

            // The violations on the record, next to the title ( only rebuilt when the count changes )
            if (police.RecordViolations != shownRecord)
            {
                shownRecord = police.RecordViolations;

                ECCRuntimeUI.SetText(policeTitle, shownRecord > 0 ? "سطح خلاف · " + Digits(shownRecord) + " تخلف ثبت‌شده" : "سطح خلاف");
            }

            policeBack.color = lit > 0 ? PoliceChasedColor : (wanted ? PoliceFinedColor : PoliceCalmColor);

            // Cooling: the stars blink
            bool blink = police.IsCooling && Mathf.Repeat(Time.time * 3, 1) < 0.5f;

            for (int index = 0; index < stars.Count; index++)
            {
                stars[index].color = index < lit && blink == false ? StarOn : StarOff;
            }

            string text;
            float bar = 0;
            Color barColor = CleanColor;

            if (police.PullingOver)
            {
                // A patrol asks the taxi to stop: the bar empties while the taxi keeps driving
                text = police.WaitingForPatrol ? "وایسا تا پلیس برسه" : "پلیس: بزن کنار! ترمز کن";
                bar = 1 - police.PullOverProgress;
                barColor = Color.Lerp(new Color(1, 0.2f, 0.2f), new Color(0.25f, 0.5f, 1), Mathf.PingPong(Time.time * 3, 1));
                wanted = true;
            }
            else if (wanted == false)
            {
                text = "رانندگی تمیز";
            }
            else if (police.CatchProgress > 0)
            {
                // Standing next to a police car: being caught
                text = "پلیس داره می‌گیرتت!";
                bar = police.CatchProgress;
                barColor = Color.Lerp(new Color(1, 0.55f, 0.2f), new Color(1, 0.2f, 0.2f), Mathf.PingPong(Time.time * 4, 1));
            }
            else if (police.IsCooling)
            {
                text = police.ChasingCops > 0 ? "پلیس داره بی‌خیال می‌شه" : "داری گم می‌شی";
                bar = 1;
            }
            else
            {
                // Driving clean: the bar fills up to the moment the police give up
                int seconds = Mathf.CeilToInt(police.forgiveAfter - police.CleanTime);

                text = "جریمه " + Digits(police.PendingFine) + " · " + Digits(Mathf.Max(1, seconds)) + " ثانیه بی‌خلاف";
                bar = police.CleanProgress;
            }

            ECCRuntimeUI.SetText(fineText, text);

            catchBack.gameObject.SetActive(wanted);
            catchFill.rectTransform.sizeDelta = new Vector2(200 * bar, 8);
            catchFill.color = barColor;
        }

        // ----- Messages -----

        void OnPickedUp(TaxiCab cab, TaxiPassenger passenger)
        {
            if (cab.IsPlayer)
            {
                string quality = passenger.pickupQuality == 2 ? "ترمز عالی!" : (passenger.pickupQuality == 1 ? "خوب بود" : "سوار شد");

                ECCToast.Show(quality, passenger.pickupQuality == 2 ? StarOn : Color.white, TaxiPassenger.GetName(passenger.kind) + " سوار شد؛ دنبال فلش برو", 1.4f);
            }
            else if (passenger.kind == TaxiPassengerKind.Vip)
            {
                ECCHintBanner.Show("Icons/crown", ECCRuntimeUI.BadColor, cab.displayName + " مسافر VIP رو برد!", "دفعه‌ی بعد زودتر برس", 2.4f, ECCHintBanner.Kind.Urgent);
            }
        }

        void OnDelivered(TaxiCab cab, TaxiPassenger passenger, int fare, int rating, int dropQuality)
        {
            if (cab.IsPlayer == false) return;

            string detail = "امتیاز مسافر: " + Digits(rating) + " از ۵";

            if (dropQuality == 2) detail += "  ·  توقف عالی!";
            if (passenger.accepted) detail += "  ·  پاداش سفر قبول‌شده";
            if (passenger.shared) detail += "  ·  سفر اشتراکی";
            if (passenger.kind == TaxiPassengerKind.Follow) detail += passenger.followLost ? "  ·  ماشین گم شد" : "  ·  تعقیب موفق!";
            if (session.StreakMultiplier > 1) detail += "  ·  کمبو ×" + Digits(session.StreakMultiplier);

            ECCToast.Show("+" + Digits(fare) + " سکه", rating >= 3 ? ECCRuntimeUI.GoodColor : ECCRuntimeUI.BadColor, detail, 1.8f);

            ECCHaptics.Vibrate(ECCHaptics.Kind.Medium);
        }

        void OnRankUp(int rank)
        {
            TaxiDriverRank.Rank reached = TaxiDriverRank.Ranks[Mathf.Clamp(rank, 0, TaxiDriverRank.Ranks.Length - 1)];

            ECCHintBanner.Show("Icons/crown", TaxiColors.Gold, "رتبه‌ی جدید: " + reached.title, reached.perk, 3, ECCHintBanner.Kind.Urgent);

            ECCRewardFx.Confetti();
        }

        void OnSharedRide(TaxiPassenger passenger)
        {
            ECCHintBanner.Show("Icons/heart", ECCRuntimeUI.GoodColor, "سفر اشتراکی!", "مسافرها هم‌مسیرن؛ کرایه‌ی هر دو " + Digits(Mathf.RoundToInt((TaxiSharedRide.FareBonus - 1) * 100)) + "٪ بیشتره", 2.4f, ECCHintBanner.Kind.Urgent);
        }

        void OnAcceptedGaveUp(TaxiPassenger passenger)
        {
            ECCHintBanner.Show("Icons/clock", ECCRuntimeUI.BadColor, "مسافرت منتظر نموند!", "سفری که قبول کردی رو زودتر برسون", 2, ECCHintBanner.Kind.Minor);
        }

        void OnVip(TaxiPassenger vip)
        {
            ECCHintBanner.Show("Icons/crown", TaxiColors.Vip, "مسافر VIP منتظره!", "چهار برابر کرایه می‌ده؛ تاکسی‌های رقیب هم دنبالشن", 2.6f, ECCHintBanner.Kind.Urgent);
        }

        /// <summary>
        /// A fined violation: what it was and the fine, for a few seconds. A warning ( no fine ) has its own message
        /// </summary>
        void OnViolation(TaxiViolation violation, int fine, int stars)
        {
            if (fine <= 0 || violation == TaxiViolation.IgnoredPolice) return;

            string detail = stars > 0 ? "هر تخلف دیگه پلیس رو جدی‌تر دنبالت می‌ندازه" : "تخلف بیشتر بکنی پلیس می‌افته دنبالت";

            ECCHintBanner.Show("Icons/shield", ECCRuntimeUI.BadColor, TaxiPolice.GetName(violation) + " · جریمه " + Digits(fine) + " سکه", detail, 3, ECCHintBanner.Kind.Urgent);
        }

        /// <summary>
        /// A violation nobody saw: a warning for a few seconds, no fine
        /// </summary>
        void OnWarned(TaxiViolation violation)
        {
            ECCHintBanner.Show("Icons/shield", new Color(1, 0.62f, 0.15f), "اخطار: " + TaxiPolice.GetName(violation), "این بار کسی ندید؛ اگه پلیس یا دوربین ببینه جریمه می‌شی و ممکنه پلیس دنبالت بیفته", 3.5f, ECCHintBanner.Kind.Minor);
        }

        void OnPullOverStarted(TaxiViolation violation)
        {
            ECCHintBanner.Show("Icons/shield", new Color(0.3f, 0.55f, 1), "پلیس: بزن کنار!", "پلیس دید: " + TaxiPolice.GetName(violation) + "؛ ترمز کن و وایسا، وگرنه دنبالت می‌افته", 3, ECCHintBanner.Kind.Urgent);
        }

        void OnPullOverDefied(int stars)
        {
            ECCHintBanner.Show("Icons/star", ECCRuntimeUI.BadColor, "به دستور پلیس توقف نکردی!", "یک ستاره‌ی خلاف دیگه؛ پلیس دنبالته", 2.6f, ECCHintBanner.Kind.Urgent);
        }

        // ----- The fine ticket -----

        static readonly Color TicketPaper = new Color(1, 0.97f, 0.88f, 1);
        static readonly Color TicketRed = new Color(0.8f, 0.12f, 0.12f, 1);
        static readonly Color TicketInk = new Color(0.2f, 0.16f, 0.12f, 1);

        const float TicketShow = 0.28f;
        const float TicketStamp = 0.45f;
        const float TicketHold = 2.8f;
        const float TicketFade = 0.4f;

        RectTransform ticket;
        CanvasGroup ticketGroup;
        RectTransform ticketStamp;
        Image ticketFlash;
        Text ticketReason;
        Text ticketWitness;
        Text ticketAmount;
        Text ticketStampText;
        float ticketTime = -1;

        /// <summary>
        /// The fine ticket: a paper card that drops in under the police panel, with a red band «برگ جریمه», what it
        /// was for, who saw it, the coins paid, and a red stamp «پرداخت شد» that slams down on it. The screen edges
        /// flash red. Built once, hidden until a fine
        /// </summary>
        void BuildTicket()
        {
            Vector2 center = new Vector2(0.5f, 0.5f);
            Vector2 top = new Vector2(0.5f, 1);

            ticketFlash = ECCRuntimeUI.CreateImage("FineFlash", safe, center, Vector2.zero, new Vector2(4000, 4000), new Color(0.9f, 0.05f, 0.05f, 0));
            ticketFlash.raycastTarget = false;

            ticket = ECCRuntimeUI.CreateRect("FineTicket", safe, top, new Vector2(0, -440), new Vector2(380, 214));
            ticketGroup = ticket.gameObject.AddComponent<CanvasGroup>();
            ticketGroup.blocksRaycasts = false;
            ticketGroup.interactable = false;

            Image shade = ECCRuntimeUI.CreateImage("Shade", ticket, center, new Vector2(0, -6), new Vector2(380, 214), new Color(0, 0, 0, 0.35f));
            shade.raycastTarget = false;
            ECCCarTheme.Round(shade);

            Image paper = ECCRuntimeUI.CreateImage("Paper", ticket, center, Vector2.zero, new Vector2(380, 214), TicketPaper);
            paper.raycastTarget = false;
            ECCCarTheme.Round(paper);

            Image band = ECCRuntimeUI.CreateImage("Band", ticket, top, new Vector2(0, -26), new Vector2(380, 52), TicketRed);
            band.raycastTarget = false;
            ECCCarTheme.Round(band);

            Text title = ECCRuntimeUI.CreateText("Title", band.transform, "برگ جریمه", 26, center, new Vector2(0, 0), new Vector2(300, 44), Color.white);
            title.raycastTarget = false;

            Image badge = ECCCarTheme.CreateIcon("Badge", band.transform, "Icons/shield", new Vector2(1, 0.5f), new Vector2(-34, 0), 34, Color.white);
            badge.raycastTarget = false;

            ticketReason = ECCRuntimeUI.CreateText("Reason", ticket, string.Empty, 22, top, new Vector2(0, -78), new Vector2(360, 34), TicketInk);
            ticketReason.raycastTarget = false;

            ticketWitness = ECCRuntimeUI.CreateText("Witness", ticket, string.Empty, 16, top, new Vector2(0, -108), new Vector2(360, 24), new Color(0.45f, 0.4f, 0.35f, 1));
            ticketWitness.raycastTarget = false;

            // The coins paid, on the right ( where Persian reading starts ), with the coin icon
            ticketAmount = ECCRuntimeUI.CreateText("Amount", ticket, string.Empty, 28, top, new Vector2(40, -160), new Vector2(200, 44), TicketRed);
            ticketAmount.raycastTarget = false;

            Image coin = ECCUIKit.CreateCoinIcon("Coin", ticket, top, new Vector2(150, -160), 36);
            coin.raycastTarget = false;

            Image stamp = ECCRuntimeUI.CreateImage("Stamp", ticket, top, new Vector2(-112, -160), new Vector2(130, 46), new Color(TicketRed.r, TicketRed.g, TicketRed.b, 0.9f));
            stamp.raycastTarget = false;
            ECCCarTheme.Round(stamp);

            ticketStamp = stamp.rectTransform;
            ticketStamp.localEulerAngles = Vector3.forward * -12;

            ticketStampText = ECCRuntimeUI.CreateText("Text", stamp.transform, "پرداخت شد", 22, center, Vector2.zero, new Vector2(126, 42), Color.white);
            ticketStampText.raycastTarget = false;

            ticket.gameObject.SetActive(false);
        }

        void OnTicketed(string reason, int paid, bool camera)
        {
            if (ticket == null) return;

            ECCRuntimeUI.SetText(ticketReason, reason);
            ECCRuntimeUI.SetText(ticketWitness, camera ? "ثبت با دوربین شهری" : "ثبت توسط پلیس");
            ECCRuntimeUI.SetText(ticketAmount, paid > 0 ? Digits(paid) + " سکه" : "سکه نداشتی");
            ECCRuntimeUI.SetText(ticketStampText, paid > 0 ? "پرداخت شد" : "ثبت شد");

            ticketTime = 0;
            ticket.gameObject.SetActive(true);
            ticket.SetAsLastSibling();

            UpdateTicket();
        }

        /// <summary>
        /// The ticket drops in with a little overshoot, the stamp slams down from big, it stays, then fades
        /// </summary>
        void UpdateTicket()
        {
            if (ticket == null || ticketTime < 0) return;

            ticketTime += Time.deltaTime;

            float time = ticketTime;
            float end = TicketHold + TicketFade;

            if (time >= end)
            {
                ticketTime = -1;
                ticket.gameObject.SetActive(false);
                ticketFlash.color = new Color(ticketFlash.color.r, ticketFlash.color.g, ticketFlash.color.b, 0);

                return;
            }

            // Drop in: from above and small, a little too big, then its size
            float show = Mathf.Clamp01(time / TicketShow);
            float overshoot = show < 1 ? Mathf.Sin(show * Mathf.PI * 0.5f) * 1.08f : 1;
            float scale = show < 1 ? Mathf.Lerp(0.6f, 1, overshoot) : Mathf.Lerp(1.04f, 1, Mathf.Clamp01((time - TicketShow) / 0.12f));

            ticket.localScale = Vector3.one * scale;
            ticket.anchoredPosition = new Vector2(0, -440 + (1 - show) * 60);

            ticketGroup.alpha = time > TicketHold ? 1 - (time - TicketHold) / TicketFade : Mathf.Clamp01(show * 2);

            // The stamp slams down
            float stampTime = Mathf.Clamp01((time - TicketStamp) / 0.14f);

            ticketStamp.gameObject.SetActive(time >= TicketStamp);
            ticketStamp.localScale = Vector3.one * Mathf.Lerp(2.4f, 1, stampTime);

            // A red flash at the start, and a smaller one when the stamp lands
            float flash = Mathf.Max(0, 0.22f * (1 - time / 0.35f));

            if (time >= TicketStamp) flash = Mathf.Max(flash, 0.12f * (1 - (time - TicketStamp) / 0.3f));

            ticketFlash.color = new Color(ticketFlash.color.r, ticketFlash.color.g, ticketFlash.color.b, Mathf.Clamp01(flash));
        }

        void OnStarsChanged(int stars)
        {
            if (stars <= 0) return;

            TaxiPolice police = TaxiPolice.Instance;

            if (police == null || police.IsCooling) return;

            string detail;

            switch (stars)
            {
                case 1: detail = "یک ماشین پلیس دنبالته؛ بی‌خلاف برون تا بی‌خیال بشه"; break;
                case 2: detail = "دو ماشین پلیس دنبالتن"; break;
                case 3: detail = "سه ماشین پلیس و میخ روی جاده!"; break;
                case 4: detail = "پلیس‌های بیشتر و راه‌بند!"; break;
                default: detail = "همه‌ی پلیس‌ها و هلیکوپتر دنبالتن!"; break;
            }

            ECCHintBanner.Show("Icons/star", ECCRuntimeUI.BadColor, "تحت تعقیب: " + Digits(stars) + " ستاره", detail, 2.2f, ECCHintBanner.Kind.Urgent);
        }

        void OnCaught(int paid, int stars)
        {
            ECCHintBanner.Show("Icons/lock", ECCRuntimeUI.BadColor, "پلیس گرفتت!", Digits(paid) + " سکه جریمه پرداخت شد", 2.4f, ECCHintBanner.Kind.Urgent);
        }

        void OnEscaped()
        {
            ECCHintBanner.Show("Icons/check", ECCRuntimeUI.GoodColor, "از دست پلیس در رفتی!", "جریمه‌ها بخشیده شد", 2, ECCHintBanner.Kind.Urgent);
        }
    }

    /// <summary>
    /// A button that reports while it is held down ( the brake ), not only clicks
    /// </summary>
    public class TaxiHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public System.Action<bool> onChanged;

        bool pressed;

        public void OnPointerDown(PointerEventData eventData)
        {
            Set(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Set(false);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Set(false);
        }

        void OnDisable()
        {
            Set(false);
        }

        void Set(bool value)
        {
            if (pressed == value) return;

            pressed = value;

            if (onChanged != null) onChanged(value);
        }
    }
}

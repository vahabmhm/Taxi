using UnityEngine;

namespace EndlessCarChase
{
    /// <summary>
    /// The player's taxi. The car drives on by itself at its cruising speed and the player steers it:
    /// - the gas pedal ( right of the steering wheel, or W / Up ) speeds it up, at most 20% over the cruising speed
    /// - the brake pedal ( left of the steering wheel, or Space / S / Down ) slows it down while held, down to a stop
    /// - with neither held it goes back to the cruising speed
    /// Driving into the ring of a waiting passenger who fits in the car, the taxi stops by itself and waits until the
    /// passenger is in ( the gas pedal drives on without them ). Their destination gets a beacon and the guide arrow
    /// points at it. Bumps and crashes during a ride lower the passengers' rating
    /// </summary>
    public class TaxiDriver : TaxiCab
    {
        [Tooltip("How quickly the brake stops the car ( throttle per second )")]
        public float brakeRate = 1.7f;

        [Tooltip("How quickly the car speeds up again after the brake is let go ( throttle per second )")]
        public float accelerateRate = 0.75f;

        [Tooltip("How quickly the gas pedal speeds the car up over its cruising speed, and lets it fall back ( throttle per second )")]
        public float gasRate = 0.6f;

        [Tooltip("How quickly the taxi brakes by itself for a waiting passenger ( throttle per second )")]
        public float autoStopRate = 2.4f;

        [Tooltip("Seconds the taxi stands still for a passenger who doesn't get in before it gives up on them")]
        public float autoStopPatience = 2.5f;

        [Tooltip("Seconds between two honks")]
        public float honkCooldown = 1.2f;

        [Tooltip("Waiting passengers this close hear the horn and wave")]
        public float honkRadius = 32;

        // Every car of the taxi city ( the player, the rival taxis, the followed car, the police ) drives with this
        // part of its chase game speed
        public const float SpeedScale = 0.7f;

        // Set by the HUD's pedals
        internal bool brakeButton;
        internal bool gasButton;

        public static TaxiDriver Instance { get; private set; }

        float nextHonk;
        ECCPowerUpManager powerUps;

        // The passenger the taxi is stopping for by itself, and the ones it gave up on or drove past with the gas
        TaxiPassenger autoStopFor;
        float autoStopWait;
        readonly System.Collections.Generic.List<TaxiPassenger> skipped = new System.Collections.Generic.List<TaxiPassenger>();

        public override bool IsPlayer
        {
            get { return true; }
        }

        public bool IsBraking
        {
            get
            {
                if (brakeButton) return true;

                return Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow);
            }
        }

        public bool IsGassing
        {
            get
            {
                if (gasButton) return true;

                return Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow);
            }
        }

        /// <summary>
        /// True while the taxi brakes by itself for a passenger, or waits while they get in
        /// </summary>
        public bool IsAutoStopping
        {
            get { return autoStopFor != null || boarding != null; }
        }

        /// <summary>
        /// With the magnet power-up the rings reach farther
        /// </summary>
        public override float ZoneReach
        {
            get
            {
                if (powerUps == null && ECCGameController.Instance) powerUps = ECCGameController.Instance.GetComponent<ECCPowerUpManager>();

                return powerUps && powerUps.IsActive(ECCPowerUpType.Magnet) ? ZoneRadius * 1.8f : ZoneRadius;
            }
        }

        /// <summary>
        /// Seats for the kind of car: vans, buses and big cars take a family, sports cars only one passenger
        /// </summary>
        public static int SeatsFor(string carName)
        {
            string name = carName.ToLowerInvariant();

            if (name.Contains("van") || name.Contains("bus") || name.Contains("suv") || name.Contains("monster")) return 3;
            if (name.Contains("race") || name.Contains("sport") || name.Contains("coupe")) return 1;

            return 2;
        }

        public static TaxiDriver Attach(ECCCar player, string carName)
        {
            TaxiDriver driver = player.gameObject.AddComponent<TaxiDriver>();
            driver.car = player;
            driver.seats = SeatsFor(carName);
            driver.displayName = "تو";

            // A city taxi cruises slower than a car in the chase ( the gas pedal adds up to 20% )
            player.speed *= SpeedScale;
            player.throttle = 1;

            // Better handling also brakes better
            driver.brakeRate *= 1 + ECCUpgrades.GetLevel(carName, ECCUpgradeType.Handling) * 0.08f;

            // The top rank drives with a golden sign
            TaxiMarkers.AddRoofSign(player, TaxiDriverRank.GoldenSign ? TaxiColors.Gold : TaxiColors.PlayerYellow);

            return driver;
        }

        protected override void OnEnable()
        {
            base.OnEnable();

            Instance = this;

            ECCCar.PlayerDamaged += OnPlayerDamaged;
            ECCCar.CarsBumped += OnCarsBumped;
        }

        protected override void OnDisable()
        {
            base.OnDisable();

            if (Instance == this) Instance = null;

            ECCCar.PlayerDamaged -= OnPlayerDamaged;
            ECCCar.CarsBumped -= OnCarsBumped;
        }

        void OnPlayerDamaged(ECCCar damaged, float amount)
        {
            if (damaged == car) Bump();
        }

        void OnCarsBumped(ECCCar striker, ECCCar victim)
        {
            if (striker == car || victim == car) Bump();
        }

        protected override void Update()
        {
            ECCGameController controller = ECCGameController.Instance;

            bool driving = controller && controller.gameStarted && controller.isGameOver == false && controller.isPaused == false;

            if (car && driving)
            {
                UpdateAutoStop();

                float target;
                float rate;

                if (IsBraking)
                {
                    // The brake pedal: slower and slower while held, down to a stop
                    target = 0;
                    rate = brakeRate;
                }
                else if (IsAutoStopping)
                {
                    // Stopping by itself in a passenger's ring, and standing while they get in
                    target = 0;
                    rate = autoStopRate;
                }
                else if (IsGassing)
                {
                    target = ECCCar.MaxThrottle;
                    rate = car.throttle < 1 ? accelerateRate + gasRate : gasRate;
                }
                else
                {
                    // Back to the cruising speed
                    target = 1;
                    rate = car.throttle > 1 ? gasRate : accelerateRate;
                }

                car.throttle = Mathf.MoveTowards(car.throttle, target, rate * Time.deltaTime);
            }

            if (Input.GetKeyDown(KeyCode.H)) Honk();

            base.Update();
        }

        // ----- Stopping for passengers by itself -----

        void UpdateAutoStop()
        {
            skipped.RemoveAll(passenger => passenger == null || passenger.IsWaiting == false);

            if (autoStopFor != null)
            {
                bool keep = autoStopFor.IsWaiting && boarding == null && WantsToStopFor(autoStopFor);

                // The gas pedal drives on without the passenger
                if (IsGassing) keep = false;

                // Standing but the passenger doesn't get in ( stopped outside the ring, or a rule forbids them ): give up
                autoStopWait = IsStopped ? autoStopWait + Time.deltaTime : 0;

                if (autoStopWait > autoStopPatience) keep = false;

                if (keep == false)
                {
                    // Not again for the same passenger, unless they got in meanwhile
                    if (autoStopFor && autoStopFor.IsWaiting && boarding != autoStopFor) skipped.Add(autoStopFor);

                    autoStopFor = null;
                    autoStopWait = 0;
                }

                return;
            }

            if (boarding != null || IsGassing || IsBraking) return;

            autoStopFor = PassengerToStopFor();
            autoStopWait = 0;
        }

        bool WantsToStopFor(TaxiPassenger passenger)
        {
            return passenger.Seats <= FreeSeats && CanTake(passenger) && skipped.Contains(passenger) == false;
        }

        /// <summary>
        /// A waiting passenger whose ring the taxi comes to a stop in if it starts braking now: ahead of it ( or
        /// under it ), close to its line, within its braking distance plus a little
        /// </summary>
        TaxiPassenger PassengerToStopFor()
        {
            Vector3 position = car.transform.position;
            Vector3 forward = car.transform.forward;
            forward.y = 0;

            if (forward.sqrMagnitude < 0.0001f) return null;

            forward.Normalize();

            float speed = car.CurrentSpeed;

            // The throttle falls by autoStopRate a second, so the car loses speed * autoStopRate m/s every second
            float brakingDistance = speed * speed / (2 * Mathf.Max(0.1f, car.speed * autoStopRate));
            float reach = ZoneReach;

            TaxiPassenger best = null;
            float bestAhead = float.MaxValue;

            foreach (TaxiPassenger passenger in TaxiPassenger.All)
            {
                if (passenger == null || passenger.IsWaiting == false || WantsToStopFor(passenger) == false) continue;

                Vector3 offset = passenger.pickup.zone - position;
                offset.y = 0;

                float ahead = Vector3.Dot(offset, forward);
                float side = Mathf.Abs(offset.x * forward.z - offset.z * forward.x);

                // The car passes through the ring
                if (side > reach * 0.85f) continue;

                // Close enough to stop near the middle of the ring, and not already past it
                if (ahead > brakingDistance + 0.5f || ahead < -reach * 0.5f) continue;

                if (ahead < bestAhead)
                {
                    best = passenger;
                    bestAhead = ahead;
                }
            }

            return best;
        }

        public bool CanHonk
        {
            get { return Time.time >= nextHonk; }
        }

        /// <summary>
        /// The horn: the passengers waiting nearby wave and wait a little longer
        /// </summary>
        public void Honk()
        {
            if (car == null || CanHonk == false) return;

            nextHonk = Time.time + honkCooldown;

            TaxiAudio.Honk(car.transform.position, 0.9f);

            foreach (TaxiPassenger passenger in TaxiPassenger.All)
            {
                if (passenger && passenger.IsWaiting && ECCRuntimeVisuals.FlatDistance(passenger.transform.position, car.transform.position) <= honkRadius) passenger.Wave();
            }
        }

        protected override void OnBoardingStarted(TaxiPassenger passenger)
        {
            ECCHaptics.Vibrate(ECCHaptics.Kind.Light);
        }

        protected override void OnPassengerBoarded(TaxiPassenger passenger)
        {
            passenger.ShowDestination();
        }

        protected override void OnBumped()
        {
            ECCHaptics.Vibrate(ECCHaptics.Kind.Light);
        }

        // ----- Guide -----

        /// <summary>
        /// Where the guide arrow points: the nearest destination of a passenger on board, otherwise the passenger the
        /// player should go for ( the VIP first, then the nearest one that fits in the car )
        /// </summary>
        public bool GetGuide(out Vector3 target, out Color guideColor, out bool isDestination)
        {
            target = Vector3.zero;
            guideColor = Color.white;
            isDestination = false;

            if (car == null) return false;

            Vector3 position = car.transform.position;
            float best = float.MaxValue;

            // A passenger's stop on the way comes first
            Vector3 stop;

            if (TaxiWishes.Instance && TaxiWishes.Instance.GetStop(out stop))
            {
                target = stop;
                guideColor = TaxiWishes.StopColor;
                isDestination = true;

                return true;
            }

            foreach (TaxiPassenger passenger in riding)
            {
                if (passenger == null) continue;

                // A follow ride: the followed car
                Vector3 goal = passenger.dropoff.zone;

                if (passenger.dropoffHidden)
                {
                    TaxiFollowRide ride = TaxiFollowRide.For(passenger);

                    if (ride == null) continue;

                    goal = ride.Position;
                }

                float distance = ECCRuntimeVisuals.FlatDistance(position, goal);

                if (distance < best)
                {
                    best = distance;
                    target = goal;
                    guideColor = passenger.KindColor;
                    isDestination = true;
                }
            }

            if (isDestination || FreeSeats <= 0) return isDestination;

            TaxiPassenger next = TaxiSession.Instance ? TaxiSession.Instance.BestPassengerFor(this) : null;

            if (next == null) return false;

            target = next.pickup.zone;
            guideColor = next.KindColor;

            return true;
        }
    }
}

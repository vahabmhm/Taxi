using System;
using System.Collections.Generic;
using UnityEngine;

namespace EndlessCarChase
{
    public enum TaxiViolation
    {
        RedLight = 0,      // «عبور از چراغ قرمز»
        TrafficCrash = 1,  // «تصادف با ماشین مردم»
        WrongWay = 2,      // «رانندگی در خلاف جهت»
        RamTaxi = 3,       // «کوبیدن به تاکسی دیگر»
        RamPolice = 4,     // «حمله به ماشین پلیس»
        WreckPolice = 5,   // «از کار انداختن ماشین پلیس»
        Speeding = 6,      // «سرعت غیرمجاز»: the gas held down too long
        Sidewalk = 7,      // «رانندگی روی پیاده‌رو»
        BlockCrossroad = 8,// «توقف وسط تقاطع»
        IgnoredPolice = 9, // «توقف نکردن به دستور پلیس»
    }

    /// <summary>
    /// The traffic police. A broken rule ( a red light, a crash, the wrong side, speeding, the sidewalk, stopping in
    /// a crossroad ) only counts when somebody sees it:
    /// - nobody: a warning on the screen, nothing else
    /// - a traffic camera ( TaxiTrafficCameras, at some crossroads ): a fine ticket at once, paid from the coins
    /// - a patrol car ( TaxiPatrol, driving by slowly ): it comes in front of the taxi and asks it to stop. Stopping
    ///   ( braking to a stand ) writes the fine ticket and the patrol leaves after a few seconds; driving on makes it
    ///   chase the taxi with one wanted star more
    /// - the police already chasing the taxi: heat and a fine on the record ( paid when caught )
    /// Ramming or wrecking a police car always counts. Heat sets the wanted stars; every violation already on the
    /// record makes the next one heat up more ( repeat offenders get chased sooner ):
    /// - 1 star: one police car comes after the taxi, 2: two, 3: three and spike strips, 4: five and roadblocks,
    ///   5: seven and the helicopter. More violations while chased make it worse
    /// - caught ( a police car right next to the taxi while it stands still ): the fines are paid from the run's
    ///   money and the police leave
    /// - lost ( no police car close for a while ), or driven clean ( no new violation for forgiveAfter seconds, even
    ///   with the police right behind ): the heat cools down star by star; at zero the police give up and the fines
    ///   are forgiven
    /// </summary>
    public class TaxiPolice : MonoBehaviour
    {
        public static TaxiPolice Instance { get; private set; }

        [Tooltip("Heat needed for 1 to 5 stars ( one small violation alone only costs a fine, no chase )")]
        public float[] starHeat = { 25, 60, 110, 170, 250 };

        [Tooltip("Police cars chasing the taxi at 0 to 5 stars")]
        public int[] copsPerStar = { 0, 1, 2, 3, 5, 7 };

        [Tooltip("Heat lost per second once the police lost sight of the taxi, or it drove clean long enough")]
        public float coolRate = 9;

        [Tooltip("Seconds without a police car close before the heat cools down")]
        public float coolDelay = 3;

        [Tooltip("Seconds without a new violation after which the heat cools down even with the police close: drive clean and they give up")]
        public float forgiveAfter = 15;

        [Tooltip("Seconds within which the same kind of violation counts only once")]
        public float repeatWindow = 5;

        [Tooltip("Each violation already on the record adds this share to the heat of the next one ( up to maxRepeatBonus )")]
        public float repeatHeatBonus = 0.25f;

        [Tooltip("The most extra heat for a repeat offender ( 1 = double )")]
        public float maxRepeatBonus = 1;

        [Tooltip("Seconds the gas may be held above the normal speed before it is speeding")]
        public float speedingAfter = 6;

        [Tooltip("Seconds on the sidewalk before it is a violation")]
        public float sidewalkAfter = 1;

        [Tooltip("Seconds standing still inside a crossroad before it is a violation")]
        public float blockCrossroadAfter = 4;

        [Tooltip("Patrol cars driving around the taxi")]
        public int patrolCount = 2;

        [Tooltip("A patrol car closer than this sees a violation")]
        public float patrolSight = 32;

        [Tooltip("Seconds the taxi may keep driving after the patrol asked it to stop, before the chase starts")]
        public float pullOverPatience = 6;

        [Tooltip("Seconds the taxi must stand still for the patrol to write the fine")]
        public float pullOverStopTime = 0.8f;

        [Tooltip("A police car closer than this sees the taxi")]
        public float sightDistance = 42;

        [Tooltip("A police car this close to a standing taxi catches it")]
        public float catchDistance = 6.5f;

        [Tooltip("Seconds the taxi must stand next to a police car to be caught")]
        public float catchTime = 1.6f;

        [Tooltip("Extra fine per star when caught")]
        public int finePerStar = 25;

        public float Heat { get; private set; }
        public int PendingFine { get; private set; }
        public int TotalFined { get; private set; }
        public int Violations { get; private set; }

        // Violations on the current record ( cleared when caught or when the police give up ), warnings included
        public int RecordViolations { get; private set; }
        public int TimesCaught { get; private set; }

        // 0 to 1: how close the police are to catching the taxi ( for the HUD )
        public float CatchProgress { get; private set; }

        // True while the heat is cooling ( the stars blink on the HUD )
        public bool IsCooling { get; private set; }

        // Seconds since the last violation
        public float CleanTime { get; private set; }

        /// <summary>
        /// 0 to 1: how far the clean driving is from making the police give up ( for the HUD )
        /// </summary>
        public float CleanProgress
        {
            get { return forgiveAfter > 0 ? Mathf.Clamp01(CleanTime / forgiveAfter) : 1; }
        }

        public int Stars
        {
            get { return StarsFor(Heat, starHeat); }
        }

        public static int StarsFor(float heat, float[] thresholds)
        {
            int stars = 0;

            for (int index = 0; index < thresholds.Length; index++)
            {
                if (heat >= thresholds[index]) stars = index + 1;
            }

            return stars;
        }

        public int MaxStarsThisRun { get; private set; }

        /// <summary>
        /// Called on every violation: the kind, the fine, the stars after it
        /// </summary>
        public static event Action<TaxiViolation, int, int> ViolationCommitted;

        /// <summary>
        /// The first small violation of a kind in a run: only a warning, no fine and no heat
        /// </summary>
        public static event Action<TaxiViolation> Warned;

        /// <summary>
        /// A violation somebody saw ( a camera, a patrol, the chasing police, or one against the police ): the shift's
        /// license points count these ( TaxiShiftLoss )
        /// </summary>
        public static event Action<TaxiViolation> Witnessed;

        /// <summary>
        /// A fine ticket was written: what for, the coins paid, true for a traffic camera ( false: a patrol )
        /// </summary>
        public static event Action<string, int, bool> Ticketed;

        // A patrol asks the taxi to stop ( the violation it saw )
        public static event Action<TaxiViolation> PullOverStarted;

        // The taxi didn't stop for the patrol: the stars after it
        public static event Action<int> PullOverDefied;

        /// <summary>
        /// The patrol that is stopping the taxi right now, or null
        /// </summary>
        public TaxiPatrol PullingOver { get; private set; }

        /// <summary>
        /// 0 to 1 while a patrol asks the taxi to stop: how much of the patience is used ( 1: the chase starts )
        /// </summary>
        public float PullOverProgress
        {
            get { return PullingOver && pullOverPatience > 0 ? Mathf.Clamp01(pullMoveTime / pullOverPatience) : 0; }
        }

        // True while the taxi stands still and waits for the patrol to come
        public bool WaitingForPatrol { get; private set; }

        public int TimesStopped { get; private set; }

        // The fine paid, the stars it was caught at
        public static event Action<int, int> Caught;

        public static event Action Escaped;

        public static event Action<int> StarsChanged;

        readonly List<ECCCar> cops = new List<ECCCar>();
        readonly List<ECCCar> leaving = new List<ECCCar>();
        readonly Dictionary<TaxiViolation, float> lastViolation = new Dictionary<TaxiViolation, float>();

        ECCGameController gameController;
        List<ECCCar> policePrefabs = new List<ECCCar>();
        ECCHazardSpawner hazards;

        float unseenTime;
        float catchTimer;
        float spawnTimer;
        float wrongWayTime;
        float speedingTime;
        float sidewalkTime;
        float blockTime;
        readonly List<TaxiPatrol> patrols = new List<TaxiPatrol>();
        readonly List<string> pullReasons = new List<string>();
        int pullFine;
        float pullTime;
        float pullMoveTime;
        float pullStandTime;
        float patrolTimer = 3;
        int lastStars;

        // The most stars since the record was last cleared
        int recordStars;
        int prefabIndex;

        public static TaxiPolice Enable(ECCGameController controller)
        {
            if (Instance) return Instance;

            TaxiPolice police = controller.gameObject.AddComponent<TaxiPolice>();
            police.gameController = controller;
            police.policePrefabs = TakeChasePolice(controller);

            Instance = police;

            TaxiTrafficCameras.Enable(controller);

            return police;
        }

        /// <summary>
        /// The police cars of the chase game: their prefabs are kept for the traffic police, and they no longer come by
        /// themselves ( only after a violation ). Safe to call more than once
        /// </summary>
        public static List<ECCCar> TakeChasePolice(ECCGameController controller)
        {
            ECCSpawnAroundObject spawner = controller ? controller.GetComponent<ECCSpawnAroundObject>() : null;

            if (spawner == null) return new List<ECCCar>();

            // Already taken from this scene's spawner
            if (spawner == chaseSpawner && chasePolice != null) return chasePolice;

            chaseSpawner = spawner;

            ECCSpawnTuning tuning = new ECCSpawnTuning(spawner);

            chasePolice = tuning.GetPolicePrefabs();

            tuning.ClearGroups(ECCSpawnTuning.GroupKind.Police);

            return chasePolice;
        }

        static List<ECCCar> chasePolice;
        static ECCSpawnAroundObject chaseSpawner;

        /// <summary>
        /// The fine of a violation and the heat it adds
        /// </summary>
        public static void GetPenalty(TaxiViolation violation, out int fine, out float heat)
        {
            switch (violation)
            {
                case TaxiViolation.RedLight: fine = 40; heat = 18; break;
                case TaxiViolation.TrafficCrash: fine = 60; heat = 20; break;
                case TaxiViolation.WrongWay: fine = 15; heat = 8; break;
                case TaxiViolation.RamTaxi: fine = 20; heat = 10; break;
                case TaxiViolation.RamPolice: fine = 100; heat = 45; break;
                case TaxiViolation.Speeding: fine = 25; heat = 8; break;
                case TaxiViolation.Sidewalk: fine = 30; heat = 12; break;
                case TaxiViolation.BlockCrossroad: fine = 15; heat = 6; break;
                case TaxiViolation.IgnoredPolice: fine = 50; heat = 0; break;
                default: fine = 150; heat = 60; break;
            }
        }

        public static string GetName(TaxiViolation violation)
        {
            switch (violation)
            {
                case TaxiViolation.RedLight: return "عبور از چراغ قرمز";
                case TaxiViolation.TrafficCrash: return "تصادف با ماشین مردم";
                case TaxiViolation.WrongWay: return "رانندگی در خلاف جهت";
                case TaxiViolation.RamTaxi: return "کوبیدن به تاکسی دیگر";
                case TaxiViolation.RamPolice: return "حمله به ماشین پلیس";
                case TaxiViolation.Speeding: return "سرعت غیرمجاز";
                case TaxiViolation.Sidewalk: return "رانندگی روی پیاده‌رو";
                case TaxiViolation.BlockCrossroad: return "توقف وسط تقاطع";
                case TaxiViolation.IgnoredPolice: return "توقف نکردن به دستور پلیس";
                default: return "از کار انداختن ماشین پلیس";
            }
        }

        /// <summary>
        /// Most violations only count when the police or a camera sees them; the ones against the police always do
        /// </summary>
        public static bool NeedsWitness(TaxiViolation violation)
        {
            return violation != TaxiViolation.RamPolice && violation != TaxiViolation.WreckPolice && violation != TaxiViolation.IgnoredPolice;
        }

        /// <summary>
        /// The heat that gives one wanted star more than now ( the most at 5 stars )
        /// </summary>
        public static float HeatForOneMoreStar(float heat, float[] thresholds)
        {
            int stars = StarsFor(heat, thresholds);

            if (stars >= thresholds.Length) return heat;

            return Mathf.Max(heat, thresholds[stars]);
        }

        /// <summary>
        /// The heat of a violation, more for each one already on the record ( bonus per violation, up to maxBonus )
        /// </summary>
        public static float RepeatHeat(float heat, int onRecord, float bonus, float maxBonus)
        {
            return heat * (1 + Mathf.Min(Mathf.Max(0, onRecord) * bonus, maxBonus));
        }

        void Start()
        {
            hazards = gameController.GetComponent<ECCHazardSpawner>();

            TaxiTrafficLights.PlayerRanRedLight += OnRedLight;
            ECCTraffic.PlayerCrashed += OnTrafficCrash;
            ECCCar.CarsBumped += OnCarsBumped;
            ECCCar.CarDestroyed += OnCarDestroyed;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;

            TaxiTrafficLights.PlayerRanRedLight -= OnRedLight;
            ECCTraffic.PlayerCrashed -= OnTrafficCrash;
            ECCCar.CarsBumped -= OnCarsBumped;
            ECCCar.CarDestroyed -= OnCarDestroyed;
        }

        bool IsPlaying
        {
            get { return gameController && gameController.gameStarted && gameController.isGameOver == false && gameController.startDelay <= 0 && gameController.playerObject && gameController.playerObject.health > 0; }
        }

        // ----- Violations -----

        void OnRedLight(Vector2Int crossroad)
        {
            Commit(TaxiViolation.RedLight);
        }

        void OnTrafficCrash(ECCCar car)
        {
            Commit(TaxiViolation.TrafficCrash);
        }

        void OnCarsBumped(ECCCar striker, ECCCar victim)
        {
            if (striker == null || victim == null || striker.IsPlayer == false) return;

            // Ramming a patrol: it chases the taxi at once
            TaxiPatrol patrol = victim.GetComponent<TaxiPatrol>();

            if (patrol)
            {
                if (patrol == PullingOver) EndPullOver();

                patrols.Remove(patrol);

                Commit(TaxiViolation.RamPolice);

                ECCCar chaser = patrol.TurnIntoChaser(Mathf.Max(1, Stars));

                if (chaser) cops.Add(chaser);

                return;
            }

            if (cops.Contains(victim)) Commit(TaxiViolation.RamPolice);
            else if (victim.GetComponent<TaxiRival>()) Commit(TaxiViolation.RamTaxi);
        }

        void OnCarDestroyed(ECCCar car)
        {
            if (cops.Contains(car))
            {
                cops.Remove(car);

                if (IsPlaying) Commit(TaxiViolation.WreckPolice);
            }
        }

        /// <summary>
        /// A violation: heat and a fine on the record. The same kind counts once every few seconds
        /// </summary>
        public void Commit(TaxiViolation violation)
        {
            if (IsPlaying == false) return;

            float last;

            if (lastViolation.TryGetValue(violation, out last) && Time.time - last < repeatWindow) return;

            lastViolation[violation] = Time.time;

            Violations++;

            Vector3 position = gameController.playerObject.transform.position;
            Vector2Int crossroad;

            // Against the police, or right in front of the police already chasing the taxi: the chase gets worse
            if (NeedsWitness(violation) == false || (Stars > 0 && ChaserSees(position)))
            {
                AddToRecord(violation);
                return;
            }

            // A patrol saw it: it comes to stop the taxi ( the one already stopping it adds this one to the ticket )
            TaxiPatrol patrol = PullingOver ? PullingOver : PatrolThatSees(position);

            if (patrol)
            {
                PullOver(patrol, violation);
                return;
            }

            // A traffic camera saw it: a fine ticket at once
            if (TaxiTrafficCameras.Instance && TaxiTrafficCameras.Instance.Sees(position, out crossroad))
            {
                CameraTicket(violation, crossroad);
                return;
            }

            // Nobody saw it: only a warning
            ECCHaptics.Vibrate(ECCHaptics.Kind.Light);

            if (Warned != null) Warned(violation);

            // Levels that allow no violation at all still see it
            if (ViolationCommitted != null) ViolationCommitted(violation, 0, Stars);
        }

        /// <summary>
        /// The fine of a violation and its heat, with the police crackdown of the city events ( doubled fines )
        /// </summary>
        static void GetPenaltyNow(TaxiViolation violation, out int fine, out float heat)
        {
            GetPenalty(violation, out fine, out heat);

            if (TaxiCityEvents.Instance)
            {
                fine = Mathf.RoundToInt(fine * TaxiCityEvents.Instance.FineMultiplier);
                heat *= TaxiCityEvents.Instance.HeatMultiplier;
            }
        }

        /// <summary>
        /// A violation the chasing police saw: heat and a fine on the record ( paid when caught )
        /// </summary>
        void AddToRecord(TaxiViolation violation)
        {
            RecordViolations++;

            // Seen: the cooling and the clean driving start over
            unseenTime = 0;
            CleanTime = 0;

            int fine;
            float heat;

            GetPenaltyNow(violation, out fine, out heat);

            // A repeat offender: each violation already on the record ( this one not counted ) heats it up more
            heat = RepeatHeat(heat, RecordViolations - 1, repeatHeatBonus, maxRepeatBonus);

            PendingFine += fine;
            Heat = Mathf.Min(Heat + heat, starHeat[starHeat.Length - 1] + 60);

            UpdateStars();

            ECCHaptics.Vibrate(ECCHaptics.Kind.Medium);

            if (Witnessed != null) Witnessed(violation);

            if (ViolationCommitted != null) ViolationCommitted(violation, fine, Stars);
        }

        bool ChaserSees(Vector3 position)
        {
            foreach (ECCCar cop in cops)
            {
                if (cop && ECCRuntimeVisuals.FlatDistance(cop.transform.position, position) <= sightDistance) return true;
            }

            return false;
        }

        TaxiPatrol PatrolThatSees(Vector3 position)
        {
            TaxiPatrol best = null;
            float bestDistance = patrolSight;

            foreach (TaxiPatrol patrol in patrols)
            {
                if (patrol == null || patrol.car == null || patrol.car.health <= 0 || patrol.state != TaxiPatrol.State.Cruise) continue;

                float distance = ECCRuntimeVisuals.FlatDistance(patrol.transform.position, position);

                if (distance <= bestDistance)
                {
                    best = patrol;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Pays a fine from the coins: the money of this run first, then the coin wallet. Returns the coins paid
        /// ( never more than there are )
        /// </summary>
        int PayFine(int amount)
        {
            if (amount <= 0) return 0;

            int fromRun = Mathf.Min(amount, Mathf.Max(0, gameController.score));

            if (fromRun > 0) gameController.ChangeScore(-fromRun);

            int fromWallet = Mathf.Min(amount - fromRun, ECCWallet.Balance);

            if (fromWallet > 0 && ECCWallet.TrySpend(fromWallet) == false) fromWallet = 0;

            return fromRun + fromWallet;
        }

        void CameraTicket(TaxiViolation violation, Vector2Int crossroad)
        {
            RecordViolations++;
            CleanTime = 0;

            int fine;
            float heat;

            GetPenaltyNow(violation, out fine, out heat);

            int paid = PayFine(fine);

            TotalFined += paid;

            TaxiTrafficCameras.Instance.Flash(crossroad);

            ECCHaptics.Vibrate(ECCHaptics.Kind.Medium);
            TaxiAudio.Play(TaxiAudio.Bad);

            if (Ticketed != null) Ticketed(GetName(violation), paid, true);

            if (Witnessed != null) Witnessed(violation);

            if (ViolationCommitted != null) ViolationCommitted(violation, 0, Stars);
        }

        // ----- Patrols and stopping the taxi -----

        void PullOver(TaxiPatrol patrol, TaxiViolation violation)
        {
            RecordViolations++;
            CleanTime = 0;

            int fine;
            float heat;

            GetPenaltyNow(violation, out fine, out heat);

            pullFine += fine;

            string reason = GetName(violation);

            if (pullReasons.Contains(reason) == false) pullReasons.Add(reason);

            bool started = PullingOver == null;

            if (started)
            {
                PullingOver = patrol;
                pullTime = 0;
                pullMoveTime = 0;
                pullStandTime = 0;

                patrol.StartPullOver();
            }

            ECCHaptics.Vibrate(ECCHaptics.Kind.Medium);

            if (started && PullOverStarted != null) PullOverStarted(violation);

            if (Witnessed != null) Witnessed(violation);

            if (ViolationCommitted != null) ViolationCommitted(violation, 0, Stars);
        }

        void UpdatePullOver(ECCCar player)
        {
            WaitingForPatrol = false;

            if (PullingOver == null) return;

            ECCCar patrolCar = PullingOver.car;

            // The patrol was wrecked on the way ( by the traffic ): the stop is forgotten
            if (patrolCar == null || patrolCar.health <= 0)
            {
                EndPullOver();
                return;
            }

            pullTime += Time.deltaTime;

            float distance = ECCRuntimeVisuals.FlatDistance(player.transform.position, patrolCar.transform.position);
            bool standing = player.CurrentSpeed < 0.8f;

            // Standing still close to the patrol ( or waiting long enough for one that can't get through )
            if (standing && (distance < 20 || pullTime > 12)) pullStandTime += Time.deltaTime;
            else pullStandTime = Mathf.Max(0, pullStandTime - Time.deltaTime);

            WaitingForPatrol = standing && distance >= 20;

            // Only driving on uses up the patience; waiting for the patrol to come doesn't
            if (player.CurrentSpeed > 2.5f) pullMoveTime += Time.deltaTime;

            if (pullStandTime >= pullOverStopTime) StoppedForPatrol();
            else if (pullMoveTime >= pullOverPatience || distance > 60) DefyPatrol();
        }

        /// <summary>
        /// The taxi stopped: the fine ticket is written and paid, the patrol drives off after a few seconds
        /// </summary>
        void StoppedForPatrol()
        {
            int paid = PayFine(pullFine);

            TotalFined += paid;
            TimesStopped++;

            string reasons = string.Join("، ", pullReasons.ToArray());

            PullingOver.Release();

            EndPullOver();

            ECCHaptics.Vibrate(ECCHaptics.Kind.Medium);
            TaxiAudio.Play(TaxiAudio.Bad);

            if (Ticketed != null) Ticketed(reasons, paid, false);
        }

        /// <summary>
        /// The taxi drove on: the patrol chases it, one wanted star more, and the fine goes on the record
        /// </summary>
        void DefyPatrol()
        {
            TaxiPatrol patrol = PullingOver;
            int fine = pullFine;

            EndPullOver();

            patrols.Remove(patrol);

            int ignoreFine;
            float ignoreHeat;

            GetPenaltyNow(TaxiViolation.IgnoredPolice, out ignoreFine, out ignoreHeat);

            Violations++;
            RecordViolations++;
            PendingFine += fine + ignoreFine;

            Heat = HeatForOneMoreStar(Heat, starHeat);

            unseenTime = 0;
            CleanTime = 0;

            UpdateStars();

            ECCCar chaser = patrol ? patrol.TurnIntoChaser(Stars) : null;

            if (chaser) cops.Add(chaser);

            ECCHaptics.Vibrate(ECCHaptics.Kind.Heavy);

            if (PullOverDefied != null) PullOverDefied(Stars);

            if (Witnessed != null) Witnessed(TaxiViolation.IgnoredPolice);

            if (ViolationCommitted != null) ViolationCommitted(TaxiViolation.IgnoredPolice, 0, Stars);
        }

        void EndPullOver()
        {
            PullingOver = null;
            pullFine = 0;
            pullReasons.Clear();
            pullTime = 0;
            pullMoveTime = 0;
            pullStandTime = 0;
            WaitingForPatrol = false;
        }

        /// <summary>
        /// Keeps patrolCount patrols around the taxi: new ones come from out of view, far or finished ones are removed
        /// </summary>
        void UpdatePatrols(ECCCar player)
        {
            Camera view = Camera.main;
            Vector3 center = player.transform.position;

            for (int index = patrols.Count - 1; index >= 0; index--)
            {
                TaxiPatrol patrol = patrols[index];

                // Broken down ones are taken away by ECCCar
                if (patrol == null || patrol.car == null || patrol.car.health <= 0)
                {
                    patrols.RemoveAt(index);
                    continue;
                }

                if (patrol == PullingOver) continue;

                float distance = ECCRuntimeVisuals.FlatDistance(patrol.transform.position, center);
                bool hidden = view == null || ECCRuntimeVisuals.IsInView(view, patrol.transform.position) == false;

                if (distance > 110 || (patrol.DoneLeaving && hidden && distance > 35))
                {
                    patrols.RemoveAt(index);
                    Destroy(patrol.gameObject);
                }
            }

            patrolTimer -= Time.deltaTime;

            if (patrols.Count < patrolCount && patrolTimer <= 0 && policePrefabs.Count > 0 && TaxiCity.IsActive)
            {
                patrolTimer = 6;

                ECCCar prefab = policePrefabs[prefabIndex++ % policePrefabs.Count];

                Vector3 away = Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0) * Vector3.forward;
                Vector3 point = ECCRuntimeVisuals.OutOfView(center, away, 45, gameController.groundLayer);

                TaxiSpot spot = TaxiCity.SpotNear(point, true);

                patrols.Add(TaxiPatrol.Create(prefab, spot.zone, spot.streetDirection));
            }
        }

        public int PatrolCount
        {
            get { return patrols.Count; }
        }

        void CheckWrongWay(ECCCar player)
        {
            Vector3 position = player.transform.position;
            Vector2Int crossroad;

            if (player.CurrentSpeed < 6 || TaxiCity.InCrossroad(position, out crossroad))
            {
                wrongWayTime = 0;
                return;
            }

            float spacing = TaxiCity.Spacing;
            Vector3 heading = TaxiCity.Snap(player.transform.forward);

            // The side of the street's center line the car drives on, seen from its heading ( right is positive )
            float side;

            if (heading.z != 0) side = (position.x - Mathf.Round(position.x / spacing) * spacing) * heading.z;
            else side = -(position.z - Mathf.Round(position.z / spacing) * spacing) * heading.x;

            wrongWayTime = side < -1.3f ? wrongWayTime + Time.deltaTime : 0;

            if (wrongWayTime > 5)
            {
                wrongWayTime = 0;
                Commit(TaxiViolation.WrongWay);
            }
        }

        /// <summary>
        /// Speeding: the gas pedal held above the normal speed for too long
        /// </summary>
        void CheckSpeeding(ECCCar player)
        {
            speedingTime = player.throttle > 1.1f && player.CurrentSpeed > 6 ? speedingTime + Time.deltaTime : 0;

            if (speedingTime > speedingAfter)
            {
                speedingTime = 0;
                Commit(TaxiViolation.Speeding);
            }
        }

        /// <summary>
        /// The sidewalk ( the edge of the street, beyond the lanes ) and standing still inside a crossroad
        /// </summary>
        void CheckStreetUse(ECCCar player)
        {
            Vector3 position = player.transform.position;
            Vector2Int crossroad;
            bool inCrossroad = TaxiCity.InCrossroad(position, out crossroad);

            // Inside a crossroad, standing still: the cross traffic is blocked
            blockTime = inCrossroad && player.CurrentSpeed < 0.5f ? blockTime + Time.deltaTime : 0;

            if (blockTime > blockCrossroadAfter)
            {
                blockTime = 0;
                Commit(TaxiViolation.BlockCrossroad);
            }

            // How far from the middle of its street the car is
            float spacing = TaxiCity.Spacing;
            Vector3 heading = TaxiCity.Snap(player.transform.forward);
            float offset = heading.z != 0 ? position.x - Mathf.Round(position.x / spacing) * spacing : position.z - Mathf.Round(position.z / spacing) * spacing;

            sidewalkTime = inCrossroad == false && Mathf.Abs(offset) > SidewalkFrom && player.CurrentSpeed > 1 ? sidewalkTime + Time.deltaTime : 0;

            if (sidewalkTime > sidewalkAfter)
            {
                sidewalkTime = 0;
                Commit(TaxiViolation.Sidewalk);
            }
        }

        /// <summary>
        /// The middle of a car this far from the middle of the street is on the sidewalk ( the lanes are at 3,
        /// the passengers stand at 6 )
        /// </summary>
        public const float SidewalkFrom = 5.2f;

        // ----- The chase -----

        void Update()
        {
            CleanUp();

            if (IsPlaying == false) return;

            ECCCar player = gameController.playerObject;

            UpdatePatrols(player);
            UpdatePullOver(player);

            CheckWrongWay(player);
            CheckSpeeding(player);
            CheckStreetUse(player);

            int stars = Stars;

            // Enough police cars for the stars
            spawnTimer -= Time.deltaTime;

            if (stars > 0 && cops.Count < copsPerStar[Mathf.Min(stars, copsPerStar.Length - 1)] && spawnTimer <= 0)
            {
                spawnTimer = 2.2f;
                SpawnCop(player, stars);
            }

            bool seen = false;
            float nearest = float.MaxValue;

            foreach (ECCCar cop in cops)
            {
                float distance = ECCRuntimeVisuals.FlatDistance(cop.transform.position, player.transform.position);

                nearest = Mathf.Min(nearest, distance);

                if (distance <= sightDistance) seen = true;
            }

            // Caught: a police car next to the taxi standing ( almost ) still
            if (stars > 0 && nearest <= catchDistance && player.CurrentSpeed < 3)
            {
                catchTimer += Time.deltaTime;

                if (catchTimer >= catchTime) Catch(player);
            }
            else
            {
                catchTimer = Mathf.Max(0, catchTimer - Time.deltaTime * 2);
            }

            CatchProgress = stars > 0 ? Mathf.Clamp01(catchTimer / catchTime) : 0;

            // Cooling down while unseen, or after driving clean for a while even with the police right behind
            unseenTime = seen ? 0 : unseenTime + Time.deltaTime;
            CleanTime += Time.deltaTime;

            IsCooling = Heat > 0 && (unseenTime >= coolDelay || CleanTime >= forgiveAfter);

            if (IsCooling)
            {
                Heat = Mathf.Max(0, Heat - coolRate * Time.deltaTime);

                if (Heat <= 0) Escape();
            }

            UpdateStars();
        }

        void UpdateStars()
        {
            int stars = Stars;

            MaxStarsThisRun = Mathf.Max(MaxStarsThisRun, stars);
            recordStars = Mathf.Max(recordStars, stars);

            if (hazards)
            {
                hazards.spikeStrips = stars >= 3;
                hazards.roadblocks = stars >= 4;
            }

            if (stars >= 5) ECCPoliceHelicopter.Spawn(gameController);
            else if (ECCPoliceHelicopter.Active && lastStars >= 5) ECCPoliceHelicopter.Active.Dismiss();

            if (stars != lastStars)
            {
                if (stars > lastStars) TaxiAudio.Play(TaxiAudio.Siren, 0.6f);

                lastStars = stars;

                if (StarsChanged != null) StarsChanged(stars);
            }
        }

        void SpawnCop(ECCCar player, int stars)
        {
            if (policePrefabs.Count == 0) return;

            ECCCar prefab = policePrefabs[prefabIndex++ % policePrefabs.Count];

            Vector3 away = Quaternion.Euler(0, UnityEngine.Random.Range(0f, 360f), 0) * Vector3.forward;
            Vector3 point = ECCRuntimeVisuals.OutOfView(player.transform.position, away, 40, gameController.groundLayer);

            if (TaxiCity.IsActive) point = TaxiCity.SpotNear(point, true).zone;

            Vector3 toPlayer = player.transform.position - point;
            toPlayer.y = 0;

            ECCCar cop = Instantiate(prefab, point, Quaternion.LookRotation(toPlayer.sqrMagnitude > 0.01f ? TaxiCity.Snap(toPlayer) : Vector3.forward));

            // As slow as the rest of the taxi city, then faster with more stars
            cop.speed = cop.speed * TaxiDriver.SpeedScale + stars * 0.5f;

            ECCCopVariant.Toughen(cop, 0);

            if (stars >= 3) ECCCopVariant.RollAndApply(cop, 0.1f * stars, 0.08f * stars, stars >= 4 ? 0.1f * stars : 0);

            cops.Add(cop);
        }

        void Catch(ECCCar player)
        {
            int stars = Stars;
            int fine = PendingFine + stars * finePerStar;

            // Paid from the coins: the money of this run first, then the wallet
            int paid = PayFine(fine);

            TotalFined += paid;
            TimesCaught++;

            // A short moment to drive off
            player.invulnerableTime = Mathf.Max(player.invulnerableTime, 3);

            ResetRecord();

            TaxiAudio.Play(TaxiAudio.Bad);

            if (Caught != null) Caught(paid, stars);
        }

        void Escape()
        {
            // Only a real chase ( at least one star ) is an escape; a small violation is simply forgotten
            bool chased = recordStars > 0;

            ResetRecord();

            if (chased == false) return;

            ECCMissions.Report(ECCMissionType.EscapePolice, 1);

            if (Escaped != null) Escaped();
        }

        /// <summary>
        /// The record is cleared and the police drive away
        /// </summary>
        void ResetRecord()
        {
            Heat = 0;
            PendingFine = 0;
            RecordViolations = 0;
            recordStars = 0;
            catchTimer = 0;
            CatchProgress = 0;
            IsCooling = false;

            foreach (ECCCar cop in cops)
            {
                if (cop == null) continue;

                Vector3 away = cop.transform.position - gameController.playerObject.transform.position;
                away.y = 0;

                Vector3 target = cop.transform.position + (away.sqrMagnitude > 0.01f ? away.normalized : cop.transform.forward) * 500;

                cop.aiTarget = () => target;

                leaving.Add(cop);
            }

            cops.Clear();

            UpdateStars();
        }

        void CleanUp()
        {
            cops.RemoveAll(cop => cop == null || cop.health <= 0);

            Camera view = Camera.main;
            Vector3 center = gameController && gameController.playerObject ? gameController.playerObject.transform.position : Vector3.zero;

            for (int index = leaving.Count - 1; index >= 0; index--)
            {
                ECCCar cop = leaving[index];

                if (cop == null)
                {
                    leaving.RemoveAt(index);
                    continue;
                }

                bool far = ECCRuntimeVisuals.FlatDistance(cop.transform.position, center) > 70;

                if (far || (view && ECCRuntimeVisuals.IsInView(view, cop.transform.position) == false && ECCRuntimeVisuals.FlatDistance(cop.transform.position, center) > 35))
                {
                    leaving.RemoveAt(index);
                    Destroy(cop.gameObject);
                }
            }
        }

        public int ChasingCops
        {
            get { return cops.Count; }
        }
    }
}

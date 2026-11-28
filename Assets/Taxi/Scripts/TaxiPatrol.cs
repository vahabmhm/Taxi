using UnityEngine;

namespace EndlessCarChase
{
    /// <summary>
    /// A police patrol car of the taxi city ( TaxiPolice spawns and runs them ):
    /// - Cruise: drives the streets slowly to random places, stops at red lights and behind cars, and never hurts
    ///   the taxi; it simply passes by
    /// - PullOver: it saw the taxi break a rule. Siren and a flashing light on the roof; it drives in front of the
    ///   taxi and stops there, waiting for the taxi to stop ( TaxiPolice decides: a fine, or a chase )
    /// - Leave: done ( the fine is written ): it waits a few seconds, then drives off and is removed out of view
    /// </summary>
    public class TaxiPatrol : MonoBehaviour
    {
        public enum State { Cruise, PullOver, Leave }

        [Tooltip("Throttle while cruising ( slow, the patrol passes by )")]
        public float cruiseThrottle = 0.55f;

        [Tooltip("How far in front of the taxi the patrol stops")]
        public float stopAhead = 9;

        [Tooltip("Seconds the patrol stays after writing the fine")]
        public float leaveDelay = 3;

        public State state { get; private set; }

        public ECCCar car { get; private set; }

        /// <summary>
        /// Finished with the taxi and already driving away ( it can be removed once out of view )
        /// </summary>
        public bool DoneLeaving
        {
            get { return state == State.Leave && leaveTime > leaveDelay; }
        }

        Vector3 destination;
        float destinationTime;
        float leaveTime;
        float baseSpeed;
        Transform lamp;
        Material lampRed;
        Material lampBlue;
        float sirenTime;

        static readonly Color LampRed = new Color(1, 0.15f, 0.15f);
        static readonly Color LampBlue = new Color(0.2f, 0.45f, 1);

        public static TaxiPatrol Create(ECCCar prefab, Vector3 position, Vector3 direction)
        {
            ECCCar car = Instantiate(prefab, position, Quaternion.LookRotation(direction));
            car.name = "PolicePatrol";

            TaxiPatrol patrol = car.gameObject.AddComponent<TaxiPatrol>();
            patrol.car = car;
            patrol.baseSpeed = car.speed * TaxiDriver.SpeedScale;

            car.speed = patrol.baseSpeed;
            car.throttle = patrol.cruiseThrottle;
            car.harmless = true;
            car.avoidObstacles = true;
            car.aiTarget = patrol.SteerTarget;

            patrol.PickDestination();

            return patrol;
        }

        /// <summary>
        /// Saw a violation: comes to stop the taxi
        /// </summary>
        public void StartPullOver()
        {
            if (state != State.Cruise || car == null) return;

            state = State.PullOver;

            // A little faster than the taxi's normal speed, to get in front of it
            car.speed = baseSpeed * 1.25f;

            ShowLamp(true);

            TaxiAudio.Play(TaxiAudio.Siren, 0.5f);
        }

        /// <summary>
        /// The fine is written: it leaves after a few seconds
        /// </summary>
        public void Release()
        {
            if (car == null) return;

            state = State.Leave;
            leaveTime = 0;
            car.speed = baseSpeed;

            ShowLamp(false);
        }

        /// <summary>
        /// The taxi didn't stop ( or rammed it ): this car joins the chase. It's an ordinary chasing police car from now on
        /// </summary>
        public ECCCar TurnIntoChaser(int stars)
        {
            if (car == null) return null;

            car.harmless = false;
            car.aiTarget = null;
            car.throttle = 1;
            car.speed = baseSpeed + stars * 0.5f;

            ShowLamp(false);

            ECCCar chaser = car;

            Destroy(this);

            return chaser;
        }

        void PickDestination()
        {
            Vector3 center = car ? car.transform.position : transform.position;

            if (ECCGameController.Instance && ECCGameController.Instance.playerObject && Random.value < 0.6f)
            {
                // Mostly somewhere around the taxi, so the patrols stay in the part of the city the player sees
                center = ECCGameController.Instance.playerObject.transform.position;
            }

            destination = TaxiCity.RandomSpot(center, 40, 110).zone;
            destinationTime = 0;
        }

        Vector3 PlayerPosition
        {
            get
            {
                ECCGameController controller = ECCGameController.Instance;

                return controller && controller.playerObject ? controller.playerObject.transform.position : transform.position;
            }
        }

        /// <summary>
        /// The point in front of the taxi, in its lane, where the patrol stops
        /// </summary>
        public Vector3 StopPoint
        {
            get
            {
                ECCGameController controller = ECCGameController.Instance;

                if (controller == null || controller.playerObject == null) return transform.position;

                Transform player = controller.playerObject.transform;
                Vector3 forward = TaxiCity.Snap(player.forward);

                return player.position + forward * stopAhead;
            }
        }

        /// <summary>
        /// ECCCar.aiTarget: where to steer
        /// </summary>
        Vector3 SteerTarget()
        {
            if (car == null) return transform.position;

            switch (state)
            {
                case State.PullOver: return TaxiCity.NextWaypoint(car.transform.position, StopPoint);
                case State.Leave: return leaveTime < leaveDelay ? car.transform.position + car.transform.forward : TaxiCity.NextWaypoint(car.transform.position, destination);
                default: return TaxiCity.NextWaypoint(car.transform.position, destination);
            }
        }

        void Update()
        {
            ECCGameController controller = ECCGameController.Instance;

            if (car == null || car.health <= 0 || controller == null || controller.gameStarted == false) return;

            car.chaseAngle = 3;

            if (controller.isGameOver)
            {
                car.throttle = 0;
                return;
            }

            float wanted;
            Vector3 position = car.transform.position;

            if (state == State.PullOver)
            {
                // Faster when far, braking into the stop point, standing there
                float distance = ECCRuntimeVisuals.FlatDistance(position, StopPoint);

                wanted = distance < 2.5f ? 0 : Mathf.Clamp(distance / 14, 0.35f, 1);

                // Never into the taxi itself
                if (PlayerAhead(4)) wanted = 0;

                BlinkLamp();
            }
            else
            {
                if (state == State.Leave) leaveTime += Time.deltaTime;

                destinationTime += Time.deltaTime;

                if (ECCRuntimeVisuals.FlatDistance(position, destination) < 6 || destinationTime > 30) PickDestination();

                wanted = state == State.Leave && leaveTime < leaveDelay ? 0 : cruiseThrottle;

                // Slower for the turns
                Vector3 waypoint = TaxiCity.NextWaypoint(position, destination);

                if (waypoint != destination && ECCRuntimeVisuals.FlatDistance(position, waypoint) < 12) wanted = Mathf.Min(wanted, 0.4f);

                float lineDistance;

                if (TaxiTrafficLights.Instance && TaxiTrafficLights.Instance.MustStopAhead(position, car.transform.forward, 4 + car.CurrentSpeed * 0.5f, out lineDistance)) wanted = 0;

                if (TaxiRival.TrafficAhead(car) || PlayerAhead(7)) wanted = 0;
            }

            car.throttle = Mathf.MoveTowards(car.throttle, wanted, (wanted < car.throttle ? 2.2f : 0.8f) * Time.deltaTime);
        }

        /// <summary>
        /// The taxi close in front, in this car's lane
        /// </summary>
        bool PlayerAhead(float gap)
        {
            Vector3 offset = PlayerPosition - car.transform.position;
            offset.y = 0;

            float ahead = Vector3.Dot(offset, car.transform.forward);

            return ahead > 0 && ahead < gap + car.CurrentSpeed * 0.3f && Mathf.Abs(Vector3.Dot(offset, car.transform.right)) < 2.4f;
        }

        // ----- The roof light while stopping the taxi -----

        void ShowLamp(bool on)
        {
            if (on && lamp == null)
            {
                lampRed = TaxiMarkers.Material(LampRed, 2.2f);
                lampBlue = TaxiMarkers.Material(LampBlue, 2.2f);

                lamp = ECCRuntimeVisuals.CreatePart(PrimitiveType.Cube, car.transform, Vector3.up * 2.1f, new Vector3(1.1f, 0.25f, 0.4f), lampRed);
                lamp.name = "PullOverLamp";
            }

            if (lamp) lamp.gameObject.SetActive(on);
        }

        void BlinkLamp()
        {
            if (lamp == null) return;

            sirenTime += Time.deltaTime;

            Renderer lampRenderer = lamp.GetComponent<Renderer>();

            if (lampRenderer) lampRenderer.sharedMaterial = Mathf.Repeat(sirenTime * 4, 1) < 0.5f ? lampRed : lampBlue;
        }
    }
}

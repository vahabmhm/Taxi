using System.Collections.Generic;
using UnityEngine;

namespace EndlessCarChase
{
    /// <summary>
    /// The city's traffic cameras: one at every few crossroads ( always the same ones, from the crossroad's
    /// coordinates ), on a pole at a corner. A camera sees the crossroad and the street close to it: a violation there
    /// is fined at once ( TaxiPolice ), with a white flash at the camera. Only the cameras near the player are built
    /// </summary>
    public class TaxiTrafficCameras : MonoBehaviour
    {
        public static TaxiTrafficCameras Instance { get; private set; }

        [Tooltip("One crossroad in this many has a camera")]
        public int everyNth = 3;

        [Tooltip("A camera sees this far from the middle of its crossroad")]
        public float range = 17;

        [Tooltip("Cameras are built within this many crossroads of the player")]
        public int buildRadius = 2;

        static readonly Color PoleColor = new Color(0.32f, 0.34f, 0.38f);
        static readonly Color HeadColor = new Color(0.9f, 0.9f, 0.92f);
        static readonly Color LampColor = new Color(1, 0.15f, 0.12f);
        static readonly Color FlashColor = new Color(1, 1, 0.95f);

        readonly Dictionary<Vector2Int, Transform> built = new Dictionary<Vector2Int, Transform>();
        readonly List<Vector2Int> removeList = new List<Vector2Int>();
        readonly List<Transform> flashes = new List<Transform>();
        readonly List<float> flashTimes = new List<float>();

        ECCGameController gameController;
        Vector2Int lastCenter = new Vector2Int(int.MinValue, int.MinValue);

        public static TaxiTrafficCameras Enable(ECCGameController controller)
        {
            if (Instance) return Instance;

            Instance = controller.gameObject.AddComponent<TaxiTrafficCameras>();
            Instance.gameController = controller;

            return Instance;
        }

        /// <summary>
        /// Whether a crossroad has a camera ( the same answer every run, so players can learn where they are )
        /// </summary>
        public static bool HasCamera(Vector2Int crossroad, int everyNth)
        {
            if (everyNth <= 1) return true;

            unchecked
            {
                int hash = crossroad.x * 73856093 ^ crossroad.y * 19349663;
                hash ^= hash >> 13;

                return Mathf.Abs(hash % everyNth) == 0;
            }
        }

        /// <summary>
        /// A camera that sees this point: true and its crossroad if one does
        /// </summary>
        public bool Sees(Vector3 position, out Vector2Int crossroad)
        {
            crossroad = TaxiCity.NearestCrossroad(position);

            if (HasCamera(crossroad, everyNth) == false) return false;

            return ECCRuntimeVisuals.FlatDistance(position, TaxiCity.CrossroadCenter(crossroad)) <= range;
        }

        public bool HasCameraAt(Vector2Int crossroad)
        {
            return HasCamera(crossroad, everyNth);
        }

        /// <summary>
        /// The camera took a picture: a short white flash at its head
        /// </summary>
        public void Flash(Vector2Int crossroad)
        {
            Transform camera;

            if (built.TryGetValue(crossroad, out camera) == false || camera == null) return;

            Transform flash = ECCRuntimeVisuals.CreatePart(PrimitiveType.Sphere, camera, new Vector3(0, 5.1f, 0.9f), Vector3.one * 0.4f, TaxiMarkers.Material(FlashColor, 3));
            flash.name = "Flash";

            flashes.Add(flash);
            flashTimes.Add(0);
        }

        void Update()
        {
            UpdateFlashes();

            if (TaxiCity.IsActive == false || gameController == null || gameController.playerObject == null) return;

            Vector2Int center = TaxiCity.NearestCrossroad(gameController.playerObject.transform.position);

            if (center == lastCenter) return;

            lastCenter = center;

            // The cameras that are too far away go
            removeList.Clear();

            foreach (KeyValuePair<Vector2Int, Transform> pair in built)
            {
                if (Mathf.Abs(pair.Key.x - center.x) > buildRadius + 1 || Mathf.Abs(pair.Key.y - center.y) > buildRadius + 1) removeList.Add(pair.Key);
            }

            foreach (Vector2Int key in removeList)
            {
                if (built[key]) Destroy(built[key].gameObject);
                built.Remove(key);
            }

            for (int x = -buildRadius; x <= buildRadius; x++)
            {
                for (int z = -buildRadius; z <= buildRadius; z++)
                {
                    Vector2Int crossroad = new Vector2Int(center.x + x, center.y + z);

                    if (built.ContainsKey(crossroad) || HasCamera(crossroad, everyNth) == false) continue;

                    built[crossroad] = Build(crossroad);
                }
            }
        }

        void UpdateFlashes()
        {
            for (int index = flashes.Count - 1; index >= 0; index--)
            {
                flashTimes[index] += Time.deltaTime;

                float time = flashTimes[index];
                Transform flash = flashes[index];

                if (flash == null || time > 0.35f)
                {
                    if (flash) Destroy(flash.gameObject);

                    flashes.RemoveAt(index);
                    flashTimes.RemoveAt(index);

                    continue;
                }

                // Pops up big, then shrinks away
                float size = time < 0.08f ? Mathf.Lerp(0.4f, 3.2f, time / 0.08f) : Mathf.Lerp(3.2f, 0, (time - 0.08f) / 0.27f);

                flash.localScale = Vector3.one * size;
            }
        }

        /// <summary>
        /// A pole at a corner of the crossroad, with a camera head looking into it and a small red lamp
        /// </summary>
        Transform Build(Vector2Int crossroad)
        {
            Vector3 middle = TaxiCity.CrossroadCenter(crossroad);
            float corner = TaxiCity.CrossHalf + 0.9f;

            // Always the same corner of a crossroad
            Vector3 cornerPosition = middle + new Vector3((crossroad.x & 1) == 0 ? corner : -corner, 0, (crossroad.y & 1) == 0 ? corner : -corner);

            Transform root = new GameObject("TrafficCamera").transform;
            root.position = cornerPosition;

            Vector3 look = middle - cornerPosition;
            look.y = 0;
            root.rotation = Quaternion.LookRotation(look.normalized);

            ECCRuntimeVisuals.CreatePart(PrimitiveType.Cylinder, root, Vector3.up * 2.6f, new Vector3(0.22f, 2.6f, 0.22f), TaxiMarkers.Material(PoleColor, 0.1f));
            ECCRuntimeVisuals.CreatePart(PrimitiveType.Cube, root, new Vector3(0, 5.1f, 0.3f), new Vector3(0.5f, 0.45f, 1.1f), TaxiMarkers.Material(HeadColor, 0.2f));
            ECCRuntimeVisuals.CreatePart(PrimitiveType.Cube, root, new Vector3(0, 5.45f, 0.35f), new Vector3(0.62f, 0.08f, 1.3f), TaxiMarkers.Material(PoleColor, 0.1f));
            ECCRuntimeVisuals.CreatePart(PrimitiveType.Sphere, root, new Vector3(0, 5.1f, 0.88f), Vector3.one * 0.26f, TaxiMarkers.Material(new Color(0.1f, 0.12f, 0.2f), 0.4f));
            ECCRuntimeVisuals.CreatePart(PrimitiveType.Sphere, root, new Vector3(0.2f, 5.32f, -0.15f), Vector3.one * 0.12f, TaxiMarkers.Material(LampColor, 2));

            return root;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;

            foreach (Transform camera in built.Values)
            {
                if (camera) Destroy(camera.gameObject);
            }

            built.Clear();
        }
    }
}

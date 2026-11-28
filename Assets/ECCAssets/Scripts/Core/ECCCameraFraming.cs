using UnityEngine;

namespace EndlessCarChase
{
    /// <summary>
    /// The driving camera of the taxi game, the same in every chapter and mode: a low chase camera behind the car
    /// that turns with it, so the street ahead is in view and the camera looks along the streets, not down onto
    /// the roofs. Fog hides the edge of the built city ( and of the open ground ) far ahead.
    /// Applied once per run ( the scene reloads between runs ).
    /// </summary>
    public static class ECCCameraFraming
    {
        /// <summary>
        /// Where the camera sits behind the car ( meters up and back, in the car's direction )
        /// </summary>
        public static readonly Vector3 ChaseOffset = new Vector3(0, 9, -16);

        /// <summary>
        /// How far the camera looks down ( degrees ): low enough to see far ahead, enough to see the car and the road
        /// </summary>
        public const float Pitch = 19;

        public const float FieldOfView = 55;

        /// <summary>
        /// How quickly the camera turns behind the car ( the game controller's cameraRotate )
        /// </summary>
        public const float TurnSpeed = 4;

        /// <summary>
        /// The fog that hides the end of the city, from the camera
        /// </summary>
        public const float FogStart = 50;
        public const float FogEnd = 105;

        /// <summary>
        /// The gameplay camera's near clip plane
        /// </summary>
        public const float NearClip = 0.5f;

        /// <summary>
        /// Puts the gameplay camera behind the car. Calling it again in the same run does nothing
        /// </summary>
        public static void Apply()
        {
            Camera view = Camera.main;

            if (view == null) return;

            // A marker on the camera: the scene's camera is new after every reload, so this runs once per run
            if (view.GetComponent<ECCCameraFramingMarker>() != null) return;

            view.gameObject.AddComponent<ECCCameraFramingMarker>();

            // The camera's parent is the holder that follows the car ( and plays the hit shake on its own rotation ). A
            // pivot between them turns with the car's heading, so the shake and the turning don't fight
            Transform holder = view.transform.parent;

            if (holder)
            {
                ECCChaseYaw pivot = new GameObject("ChaseYaw").AddComponent<ECCChaseYaw>();
                pivot.transform.SetParent(holder, false);

                view.transform.SetParent(pivot.transform, false);

                pivot.SnapBehindPlayer();
            }

            view.transform.localPosition = ChaseOffset;
            view.transform.localRotation = Quaternion.Euler(Pitch, 0, 0);

            if (view.orthographic == false) view.fieldOfView = FieldOfView;

            view.farClipPlane = Mathf.Max(view.farClipPlane, 300);

            // The scene's near plane ( 0.01 ) wastes almost all the depth precision: with the far plane at 300 the road
            // and the ground under it flicker against each other ( z-fighting )
            view.nearClipPlane = Mathf.Max(view.nearClipPlane, NearClip);

            ApplyFog(view);
        }

        /// <summary>
        /// Looking along the streets shows far: a fog in the sky's color hides where the built city ends. The rain,
        /// the ruins and the night set their own fog later and keep it
        /// </summary>
        static void ApplyFog(Camera view)
        {
            if (RenderSettings.fog) return;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = FogStart;
            RenderSettings.fogEndDistance = FogEnd;

            if (view.clearFlags == CameraClearFlags.SolidColor) RenderSettings.fogColor = view.backgroundColor;
        }

        /// <summary>
        /// A world direction as a screen direction for the chase camera ( up = ahead of the camera, right = its right ).
        /// Unlike a screen projection it also works for points behind the camera
        /// </summary>
        public static Vector2 ScreenDirection(Camera view, Vector3 worldDirection)
        {
            Vector3 forward = view.transform.forward;
            forward.y = 0;

            if (forward.sqrMagnitude < 0.0001f) forward = view.transform.up;

            forward.y = 0;
            forward.Normalize();

            Vector3 right = new Vector3(forward.z, 0, -forward.x);

            return new Vector2(Vector3.Dot(worldDirection, right), Vector3.Dot(worldDirection, forward));
        }
    }

    /// <summary>
    /// The pivot of the chase camera: turns smoothly to the player car's heading ( ECCCameraFraming.TurnSpeed )
    /// </summary>
    public class ECCChaseYaw : MonoBehaviour
    {
        float yaw;

        public void SnapBehindPlayer()
        {
            ECCGameController controller = ECCGameController.Instance;

            if (controller && controller.playerObject) yaw = controller.playerObject.transform.eulerAngles.y;

            transform.rotation = Quaternion.Euler(0, yaw, 0);
        }

        void LateUpdate()
        {
            ECCGameController controller = ECCGameController.Instance;

            if (controller && controller.playerObject) yaw = Mathf.LerpAngle(yaw, controller.playerObject.transform.eulerAngles.y, Time.deltaTime * ECCCameraFraming.TurnSpeed);

            // The heading, with the holder's own small rotation ( the hit shake ) on top of it
            transform.rotation = Quaternion.Euler(0, yaw, 0) * (transform.parent ? transform.parent.rotation : Quaternion.identity);
        }
    }

    /// <summary>
    /// Marks a camera that already has the shared framing
    /// </summary>
    public class ECCCameraFramingMarker : MonoBehaviour
    {
    }
}

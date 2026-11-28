using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace EndlessCarChase
{
    /// <summary>
    /// Sits next to the steering wheel slider and knows whether a finger ( or the mouse ) is on it. The slider gets the
    /// same pointer events, so dragging still turns it; this only tells the game controller when to straighten it up,
    /// even while other fingers hold the pedals
    /// </summary>
    public class ECCSteeringHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        readonly HashSet<int> pointers = new HashSet<int>();

        public bool IsHeld
        {
            get { return pointers.Count > 0; }
        }

        public static ECCSteeringHold On(Component wheel)
        {
            ECCSteeringHold hold = wheel.GetComponent<ECCSteeringHold>();

            return hold ? hold : wheel.gameObject.AddComponent<ECCSteeringHold>();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            pointers.Add(eventData.pointerId);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            pointers.Remove(eventData.pointerId);
        }

        void OnDisable()
        {
            pointers.Clear();
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) pointers.Clear();
        }
    }
}

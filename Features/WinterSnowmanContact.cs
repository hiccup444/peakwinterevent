using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

namespace PeakWinterEvent
{
    internal sealed class WinterSnowmanContact : MonoBehaviour
    {
        private struct Flight
        {
            internal Item Item;
            internal Vector3 Previous;
        }

        private readonly List<Flight> flights = new List<Flight>();
        private Collider[] shape;
        private float nextReport;

        private void OnEnable()
        {
            shape = GetComponentsInChildren<Collider>();
            GlobalEvents.OnItemThrown += OnThrow;
        }

        private void OnDisable()
        {
            GlobalEvents.OnItemThrown -= OnThrow;
            flights.Clear();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!isActiveAndEnabled || !other || other.isTrigger) return;
            var item = other.GetComponentInParent<Item>();
            if (item)
            {
                if (item.itemState == ItemState.Ground && other.attachedRigidbody)
                    Report(item.photonView);
                return;
            }
            var character = other.GetComponentInParent<Character>();
            if (character)
            {
                if (!character.data.dead) Report(character.photonView);
                return;
            }
            var body = other.attachedRigidbody;
            if (body && !body.isKinematic && !body.IsSleeping()) Report(other.GetComponentInParent<PhotonView>());
        }

        private void Report(PhotonView source)
        {
            if (!PhotonNetwork.IsMasterClient && (!source || !source.IsMine || Time.unscaledTime < nextReport)) return;
            nextReport = Time.unscaledTime + .12f;
            WinterSnowmen.Hit(this, source);
        }

        private void OnThrow(Item item)
        {
            if (!item || !item.rig || (!PhotonNetwork.IsMasterClient && !item.photonView.IsMine)) return;
            for (int i = 0; i < flights.Count; i++) if (flights[i].Item == item) { flights.RemoveAt(i); break; }
            flights.Add(new Flight { Item = item, Previous = item.rig.worldCenterOfMass });
        }

        private void FixedUpdate()
        {
            // Fast throws can cross the whole snowman in one physics tick.
            for (int i = flights.Count - 1; i >= 0; i--)
            {
                var flight = flights[i];
                var item = flight.Item;
                if (!item || !item.rig || item.itemState != ItemState.Ground || item.rig.IsSleeping())
                {
                    flights.RemoveAt(i);
                    continue;
                }
                var point = item.rig.worldCenterOfMass;
                var delta = point - flight.Previous;
                float distance = delta.magnitude;
                if (distance > .12f && distance < 30f)
                {
                    var ray = new Ray(flight.Previous, delta / distance);
                    foreach (var part in shape)
                    {
                        if (!part || !part.enabled || !part.Raycast(ray, out _, distance)) continue;
                        Report(item.photonView);
                        return;
                    }
                }
                flight.Previous = point;
                flights[i] = flight;
            }
        }
    }
}

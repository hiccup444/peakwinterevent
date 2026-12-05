using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace PeakWinterEvent
{
    internal static class WrappedScouts
    {
        internal const string Property = "hiccup.winter.wrapped.v1";
        private const byte EventCode = 180;
        private const float DecisionTimeout = 8f;
        private const int StrugglesToEscape = 5;
        private enum Stage { Request = 0, Rejected = 2, Commit = 3, Cancel = 4, Accepted = 5 }

        private sealed class Exchange
        {
            internal readonly Character Target, Giver;
            internal readonly Item Roll;
            internal readonly string Token;
            internal readonly float Expires;
            internal readonly int GiverId, TargetId, RollId;
            internal readonly string Receipt;
            internal bool Committed;

            internal Exchange(Character giver, Character target, Item roll, string token)
            {
                Giver = giver;
                Target = target;
                Roll = roll;
                Token = token;
                GiverId = giver.photonView.ViewID;
                TargetId = target.photonView.ViewID;
                RollId = roll.photonView.ViewID;
                if (roll.data != null && roll.data.guid != Guid.Empty)
                    Receipt = WrappingPaperItem.ReceiptKey(roll.data.guid);
                Expires = Time.realtimeSinceStartup + DecisionTimeout;
            }
        }

        private static bool enabled;
        private static readonly HashSet<Character> wrapped = new HashSet<Character>();
        private static readonly Dictionary<int, (int scene, Guid? run, string key)> identities = new Dictionary<int, (int, Guid?, string)>();
        private static Exchange outgoing, incoming;
        private static Character local;
        private static int struggles;
        private static float nextStruggle, nextSync;

        internal static bool IsWrapped(Character scout) => wrapped.Count != 0 && scout && wrapped.Contains(scout);

        internal static void Apply(bool value)
        {
            if (enabled == value) return;
            if (!value) { Reset(); return; }
            PhotonNetwork.NetworkingClient.EventReceived += Receive;
            enabled = true;
        }

        internal static void Reset()
        {
            if (!enabled) return;
            enabled = false;
            PhotonNetwork.NetworkingClient.EventReceived -= Receive;
            if (!ReferenceEquals(local, null)) ReleaseLocal();
            foreach (var scout in wrapped)
                if (scout) WrappingPaperAppearance.Scout(scout, false);
            wrapped.Clear();
            identities.Clear();
            local = null;
            CancelOutgoing();
            incoming = null;
            WrappedScoutInteraction.Clear();
            nextSync = 0;
        }

        private static bool CanMove(Character scout) =>
            scout && scout.IsPlayerControlled && scout.data != null && scout.data.fullyConscious && !scout.IsGhost;

        internal static bool CanTarget(Character giver, Character target) =>
            enabled && CanMove(giver) && CanMove(target) && target != giver && !IsWrapped(target);

        private static bool CanWrapNow(Character giver, Character target, Item roll)
        {
            if (!CanTarget(giver, target) || !WrappingPaperItem.CanWrap(roll) || giver.data.currentItem != roll ||
                roll.trueHolderCharacter != giver || roll.itemState != ItemState.Held) return false;
            // The native interaction ray starts at the giver's camera and accepts the target's collider.
            float reach = (Interaction.instance ? Interaction.instance.distance : 2f) + 1.2f;
            return (giver.Center - target.Center).sqrMagnitude <= reach * reach;
        }

        internal static void BeginWrap(Character target, Item roll)
        {
            var giver = Character.localCharacter;
            if (outgoing != null || !PhotonNetwork.InRoom || !CanWrapNow(giver, target, roll) || !roll.photonView.IsMine) return;
            var pending = new Exchange(giver, target, roll, Guid.NewGuid().ToString("N"));
            if (pending.Receipt == null) return;
            var room = PhotonNetwork.CurrentRoom;
            if (room.CustomProperties.ContainsKey(pending.Receipt))
            {
                if (!Equals(room.CustomProperties[pending.Receipt], "")) return;
            }
            else if (!room.SetCustomProperties(new Hashtable { [pending.Receipt] = "" })) return;
            outgoing = pending;
            if (!Send(Stage.Request, target.photonView.OwnerActorNr, pending)) outgoing = null;
        }

        private static bool Send(Stage stage, int actor, Exchange deal)
        {
            if (actor <= 0) return false;
            var data = new object[] { Property, (int)stage, deal.Token, deal.GiverId, deal.TargetId, deal.RollId };
            return PhotonNetwork.RaiseEvent(EventCode, data, new RaiseEventOptions { TargetActors = new[] { actor } },
                SendOptions.SendReliable);
        }

        private static void CancelOutgoing()
        {
            var deal = outgoing;
            outgoing = null;
            if (deal != null && PhotonNetwork.InRoom && deal.Target && deal.Target.photonView)
                Send(Stage.Cancel, deal.Target.photonView.OwnerActorNr, deal);
        }

        private static void Receive(EventData e)
        {
            if (!enabled || e.Code != EventCode || !(e.CustomData is object[] data) || data.Length != 6 ||
                !Equals(data[0], Property) || !(data[1] is int stage) || !(data[2] is string token) || !Guid.TryParseExact(token, "N", out _) ||
                !(data[3] is int giverId) || !(data[4] is int targetId) || !(data[5] is int itemId)) return;
            var me = Character.localCharacter;
            if (!me) return;
            if (stage == (int)Stage.Request && me.photonView.ViewID == targetId)
            {
                var giver = PhotonView.Find(giverId)?.GetComponent<Character>();
                var roll = PhotonView.Find(itemId)?.GetComponent<Item>();
                if (!giver || giver.photonView.OwnerActorNr != e.Sender || !roll) return;
                var deal = new Exchange(giver, me, roll, token);
                if (deal.Receipt == null || (incoming != null && (incoming.Committed || Time.realtimeSinceStartup <= incoming.Expires)) ||
                    !CanWrapNow(giver, me, roll))
                    Send(Stage.Rejected, e.Sender, deal);
                else
                {
                    incoming = deal;
                    if (!Send(Stage.Accepted, e.Sender, deal)) incoming = null;
                }
            }
            else if (stage == (int)Stage.Accepted || stage == (int)Stage.Rejected)
            {
                var deal = outgoing;
                if (deal == null || deal.Token != token || !deal.Target || deal.Target.photonView.OwnerActorNr != e.Sender) return;
                outgoing = null;
                if (stage == (int)Stage.Rejected) return;
                if (Time.realtimeSinceStartup > deal.Expires || !CanWrapNow(me, deal.Target, deal.Roll) || !deal.Roll.photonView.IsMine)
                {
                    Send(Stage.Cancel, e.Sender, deal);
                    return;
                }
                Send(Stage.Commit, e.Sender, deal);
            }
            else if (stage == (int)Stage.Commit || stage == (int)Stage.Cancel)
            {
                var deal = incoming;
                if (deal == null || deal.Token != token || !deal.Giver || deal.Giver.photonView.OwnerActorNr != e.Sender) return;
                if (deal.Committed) return;
                if (stage == (int)Stage.Commit && me == deal.Target && CanWrapNow(deal.Giver, me, deal.Roll))
                {
                    var room = PhotonNetwork.CurrentRoom;
                    // Two scouts can try to spend the same roll.
                    var claim = new Hashtable { [deal.Receipt] = deal.Token };
                    var empty = new Hashtable { [deal.Receipt] = "" };
                    if (room != null && Equals(room.CustomProperties[deal.Receipt], "") && room.SetCustomProperties(claim, empty))
                    {
                        deal.Committed = true;
                        return;
                    }
                }
                incoming = null;
            }
        }

        private static string Identity(Character scout)
        {
            var scene = scout.gameObject.scene;
            var manager = RunManager.Instance;
            Guid? run = manager ? manager.RunId : (Guid?)null;
            int id = scout.photonView.ViewID;
            if (identities.TryGetValue(id, out var saved) && saved.scene == scene.handle && saved.run == run) return saved.key;
            string key = scene.name + "/" + (run?.ToString("N") ?? "") + "/" + id;
            identities[id] = (scene.handle, run, key);
            return key;
        }

        private static void SetVisual(Character scout, bool value)
        {
            if (value ? wrapped.Add(scout) : wrapped.Remove(scout)) WrappingPaperAppearance.Scout(scout, value);
        }

        internal static void ApplyLocal(Character scout)
        {
            if (!enabled || !scout || !scout.IsLocal || IsWrapped(scout)) return;
            local = scout;
            struggles = StrugglesToEscape;
            nextStruggle = 0f;
            SetVisual(scout, true);
            WrappedScoutInteraction.ReleaseGrips(scout);
            SetPrompt(true);
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [Property] = Identity(scout) });
        }

        private static void SetPrompt(bool show)
        {
            var prompt = GUIManager.instance ? GUIManager.instance.strugglePrompt : null;
            if (!prompt) return;
            prompt.gameObject.SetActive(show);
            if (show) prompt.alpha = 1f;
        }

        private static void ReleaseLocal()
        {
            var scout = local;
            local = null;
            struggles = 0;
            if (scout)
            {
                SetVisual(scout, false);
                if (!scout.refs.afflictions || !scout.refs.afflictions.isStruggling) SetPrompt(false);
            }
            if (PhotonNetwork.InRoom) PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [Property] = "" });
        }

        // Called by the native jump-pressed path used to struggle out of a web.
        internal static void Struggle(Character scout)
        {
            if (!scout || scout != local || Time.time < nextStruggle) return;
            nextStruggle = Time.time + .3f;
            if (--struggles <= 0) ReleaseLocal();
        }

        internal static void Tick()
        {
            if (!enabled || !PhotonNetwork.InRoom || Time.unscaledTime < nextSync) return;
            nextSync = Time.unscaledTime + .15f;
            if (outgoing != null && Time.realtimeSinceStartup > outgoing.Expires) CancelOutgoing();
            if (incoming != null)
            {
                var deal = incoming;
                if (deal.Committed && PhotonNetwork.CurrentRoom.CustomProperties[deal.Receipt] is string receipt && receipt.Length != 0)
                {
                    incoming = null;
                    if ((receipt == deal.Token || receipt == "!" + deal.Token) && deal.Target == Character.localCharacter && CanMove(deal.Target))
                        ApplyLocal(deal.Target);
                }
                else if (!deal.Giver || !deal.Giver.photonView || deal.Giver.photonView.Owner == null ||
                    deal.Giver.photonView.Owner.IsInactive || !deal.Target || deal.Target != Character.localCharacter)
                    incoming = null;
            }
            WrappingPaperItem.SettleReceipts(PhotonNetwork.CurrentRoom);
            if (!ReferenceEquals(local, null))
            {
                if (!CanMove(local) || local != Character.localCharacter) ReleaseLocal();
                else SetPrompt(true);
            }
            wrapped.RemoveWhere(scout => !scout);
            foreach (var scout in Character.AllCharacters)
            {
                if (!scout || scout.IsLocal || !scout.photonView) continue;
                var recorded = scout.photonView.Owner?.CustomProperties[Property] as string;
                SetVisual(scout, !string.IsNullOrEmpty(recorded) && CanMove(scout) && recorded == Identity(scout));
            }
        }
    }
}

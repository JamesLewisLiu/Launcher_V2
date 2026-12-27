using ExcData;
using KartRider;
using KartRider.Common.Network;
using KartRider.Common.Utilities;
using KartRider.IO.Packet;
using KartRider.Logging;
using KartRider_PacketName;
using Profile;
using RiderData;
using System;
using System.Collections.Generic;
using System.Data.Common;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows.Forms.Design;
using System.Xml;
using System.Xml.Linq;

namespace KartRider.Packet
{
    /// <summary>处理 <see cref="PacketName.PcGameRequestRelay"/> 数据包。</summary>
    internal sealed class PcGameRequestRelay : BuiltInPacketHandler
    {
        public override PacketName TargetPacket => PacketName.PcGameRequestRelay;

        private static bool IsRacer(GameRoom room, Player target)
        {
            foreach (var member in room._slots)
                if (ReferenceEquals(member, target)) return true;
            return false;
        }

        private static void Notify(int roomId, Player source, Player receiver)
        {
            using var broadcast = new OutPacket("GameRelayBroadcastingPacket");
            broadcast.WriteInt(source.ID);
            broadcast.WriteInt(receiver.ID);
            MultyPlayer.BroadCast(roomId, broadcast);
        }

        protected override bool Handle(SessionGroup session, InPacket inPacket)
        {
            int roomId = RoomManager.TryGetRoomId(session.UserNo);
            var room = RoomManager.GetRoom(roomId);
            if (room == null)
            {
                return true;
            }

            if (inPacket.Available < 8) return true;
            int targetId = inPacket.ReadInt();
            int requestValue = inPacket.ReadInt();
            Player target, requester;
            lock (room.Sync)
            {
                if (!room.Started || room.SettleTriggered || (uint)targetId >= room._IDs.Length ||
                    !room.TryFindPlayer(session.UserNo, out byte slot, out bool ob, session)) return true;
                target = room._IDs[targetId] as Player;
                requester = (ob ? room.ObIDs : room._slots)[slot] as Player;
                // 观战者可请求接收车手数据；旧会话和已离座的车手不能建立路线。
                if (target == null || requester == null || target.UserNo == requester.UserNo ||
                    target.ID != targetId || !IsRacer(room, target) || target.Session == null ||
                    !ReferenceEquals(ClientManager.GetParent(target.UserNo), target.Session) ||
                    !ReferenceEquals(ClientManager.GetParent(requester.UserNo), session)) return true;
                if (!room.RelayRoutes.TryAdd((target, requester), 1)) return true;
            }
            Log.Info($"[Relay] 开启 UDP 中转 room={roomId} source={target.Nickname}({target.ID}) receiver={requester.Nickname}({requester.ID}) value={requestValue}");

            Notify(roomId, target, requester);
            return true;
        }
    }
}

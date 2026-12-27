#nullable enable
using System;
using System.Buffers.Binary;

namespace KartRider;

// 每局、每个发送者独占。仅处理已确认的单帧 Quad，不猜测其他事件的时间布局。
internal sealed class KartPositionClock
{
    private uint lastTick;
    private byte[]? lastFrame;
    private byte[]? lastEarly;
    private long nextLog;

    internal bool Accept(byte[] data, uint quadId, uint now, out string? diagnostic)
    {
        diagnostic = null;
        if (data.Length != 97 || BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16)) != 77 ||
            BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(20)) != quadId) return true;
        uint tick = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(24));
        // 用有符号差比较相邻时间，在 32 位毫秒计数回绕时仍然有效。
        int lead = unchecked((int)(tick - now));
        lock (this)
        {
            string? reason = null;
            bool pass = true;
            if (lead > 1000) { reason = "超前丢弃"; pass = false; }
            else if (lastFrame != null && unchecked((int)(tick - lastTick)) < 0)
                { reason = "乱序丢弃"; pass = false; }
            else if ((lastFrame != null && tick == lastTick && data.AsSpan().SequenceEqual(lastFrame)) ||
                     (lastEarly != null && data.AsSpan().SequenceEqual(lastEarly)))
                { reason = "重复丢弃"; pass = false; }
            else if (lead > 300) { reason = "超前放行"; lastEarly = data; }
            else
            {
                lastTick = tick;
                lastFrame = data; // 收包独立数组，转发只读取；超前告警包不推进正常时间线。
            }
            if (reason != null && Environment.TickCount64 >= nextLog)
            {
                nextLog = Environment.TickCount64 + 1000;
                diagnostic = $"{reason} tick={tick} server={now} delta={lead}ms last={lastTick}";
            }
            return pass;
        }
    }
}

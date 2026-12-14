using System;
using UnityEngine;

namespace Limen
{
    public struct LimenSinglePose
    {
        public Vector3 Position;
        public Quaternion Rotation;
    }

    public struct LimenGiantPose
    {
        public LimenSinglePose Head;
        public LimenSinglePose LeftHand;
        public LimenSinglePose RightHand;
    }

    public struct LimenFireflyState
    {
        public Vector3 Position;
        public byte Flags;
        public byte Hue;

        public bool PulseGlow => (Flags & LimenEchoProtocol.FireflyFlagPulseGlow) != 0;
        public bool DockedAtDoor4 => (Flags & LimenEchoProtocol.FireflyFlagDockAtDoor4) != 0;
        public bool TouchedLamp => (Flags & LimenEchoProtocol.FireflyFlagTouchLamp) != 0;
    }

    public struct LimenVrPosePacket
    {
        public byte Flags;
        public byte WorldId;
        public byte Door4LightCount;
        public ushort Door4Progress; // 0..1000
        public ushort Seq;
        public LimenGiantPose GiantPose;
    }

    public struct LimenWebFlyPacket
    {
        public byte Flags;
        public Vector3 Position;
        public byte Hue;
        public byte SocketPref;
        public ushort Seq;
    }

    public struct LimenSnapForWebPacket
    {
        public byte Mode;
        public ushort OnlineCount;
        public byte Door4LightCount;
        public byte Flags;
        public ushort Door4Progress;
        public byte WorldId;
        public byte FireflyCount;
        public ushort EchoTotal;
        public LimenGiantPose GiantPose;
    }

    public struct LimenSnapForVrHeader
    {
        public byte FireflyCount;
        public ushort TotalWebCount;
        public ushort SwarmDensity; // 0..1000
        public byte Door4WebLights; // 0..7
        public byte LampPulseSeq;
    }

    /// <summary>
    /// Zero-allocation little-endian binary wire codec implementing LIMEN Echo Protocol v1 1:1.
    /// Shared wire contract between Unity OpenXR client, Go relay, and Web3D firefly client.
    /// </summary>
    public static class LimenEchoProtocol
    {
        public const byte MsgVrPose = 0x01;
        public const byte MsgWebFly = 0x02;
        public const byte MsgSnapForWeb = 0x10;
        public const byte MsgSnapForVr = 0x11;

        public const int SinglePoseBytes = 12;
        public const int GiantPoseBytes = 36;
        public const int VrPosePacketBytes = 44;
        public const int WebFlyPacketBytes = 12;
        public const int SnapForWebHeaderBytes = 48;
        public const int SnapForVrHeaderBytes = 8;
        public const int FireflyWireBytes = 8;

        public const int MaxFirefliesForVr = 48;
        public const int MaxFirefliesForWeb = 20;
        public const int MaxEchoFrames = 600; // 10 Hz * 60s = 21,600 bytes raw

        // VR Pose / Snap Flags
        public const byte FlagInAttic = 1 << 0;
        public const byte FlagDoor4Open = 1 << 1;
        public const byte FlagInFinale = 1 << 2;
        public const byte FlagVrHandsAtDoor4 = 1 << 3;
        public const byte FlagLampTouched = 1 << 6;

        // Firefly Flags
        public const byte FireflyFlagPulseGlow = 1 << 0;
        public const byte FireflyFlagDockAtDoor4 = 1 << 1;
        public const byte FireflyFlagTouchLamp = 1 << 2;

        // Remote config & LAN discovery defaults (never hardcode private VPS IPs)
        public static readonly string[] DefaultRelayConfigUrls =
        {
            "https://limen.lyc.zone/relay.json",
            "https://limen-vr.pages.dev/relay.json",
            "https://oliver-luo.github.io/limen-vr/relay.json"
        };
        public const string DefaultRelayConfigUrl = "https://limen.lyc.zone/relay.json";
        public const float RelayConfigTimeoutSec = 1.8f;
        public const int LanDiscoveryUdpPort = 19181;

        // Exact Door 4 & Attic world coordinates matching LIMEN_ECHO_PROTOCOL_V1
        public static readonly Vector3 Door4WorldPosition = new Vector3(0.00f, 0.00f, -2.92f);
        public static readonly Vector3 DeskLampWorldPosition = new Vector3(1.55f, 0.72f, -1.05f);

        public static readonly Vector3[] Door4SocketWorldPositions =
        {
            new Vector3(-0.56f, 1.10f, -2.86f), // 0: left lower
            new Vector3( 0.56f, 1.10f, -2.86f), // 1: right lower
            new Vector3(-0.52f, 1.72f, -2.86f), // 2: left mid
            new Vector3( 0.52f, 1.72f, -2.86f), // 3: right mid
            new Vector3(-0.30f, 2.20f, -2.86f), // 4: left upper
            new Vector3( 0.30f, 2.20f, -2.86f), // 5: right upper
            new Vector3( 0.00f, 2.40f, -2.86f)  // 6: keystone apex
        };

        public static byte PackVrFlags(bool inAttic, bool door4Open, bool inFinale, int vrHandsAtDoor4Count, bool lampTouched)
        {
            byte f = 0;
            if (inAttic) f |= FlagInAttic;
            if (door4Open) f |= FlagDoor4Open;
            if (inFinale) f |= FlagInFinale;
            int clampedHands = Mathf.Clamp(vrHandsAtDoor4Count, 0, 2);
            if (clampedHands > 0) f |= FlagVrHandsAtDoor4;
            f |= (byte)((clampedHands & 0x03) << 4);
            if (lampTouched) f |= FlagLampTouched;
            return f;
        }

        public static int UnpackVrHandsCount(byte flags)
        {
            return (flags >> 4) & 0x03;
        }

        public static Vector3 ClampAtticFireflyPosition(Vector3 p)
        {
            float x = (float.IsNaN(p.x) || float.IsInfinity(p.x)) ? 0.0f : Mathf.Clamp(p.x, -3.00f, 3.00f);
            float y = (float.IsNaN(p.y) || float.IsInfinity(p.y)) ? 1.20f : Mathf.Clamp(p.y,  0.25f, 3.30f);
            float z = (float.IsNaN(p.z) || float.IsInfinity(p.z)) ? 0.0f : Mathf.Clamp(p.z, -3.00f, 3.00f);
            return new Vector3(x, y, z);
        }

        public static short QuantizeMm(float meters)
        {
            if (float.IsNaN(meters) || float.IsInfinity(meters)) return 0;
            int mm = Mathf.RoundToInt(meters * 1000.0f);
            if (mm < -16000) mm = -16000;
            else if (mm > 16000) mm = 16000;
            return (short)mm;
        }

        public static float DequantizeMm(short mm)
        {
            return mm * 0.001f;
        }

        public static void QuantizeQuat(Quaternion q, out short qx, out short qy, out short qz)
        {
            if (float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w) ||
                float.IsInfinity(q.x) || float.IsInfinity(q.y) || float.IsInfinity(q.z) || float.IsInfinity(q.w))
            {
                qx = 0; qy = 0; qz = 0;
                return;
            }
            float mag = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (float.IsNaN(mag) || float.IsInfinity(mag) || mag < 1e-6f)
            {
                qx = 0; qy = 0; qz = 0;
                return;
            }
            float inv = 1.0f / mag;
            float x = q.x * inv;
            float y = q.y * inv;
            float z = q.z * inv;
            float w = q.w * inv;
            if (w < 0.0f)
            {
                x = -x; y = -y; z = -z;
            }
            qx = (short)Mathf.Clamp(Mathf.RoundToInt(x * 32767.0f), -32767, 32767);
            qy = (short)Mathf.Clamp(Mathf.RoundToInt(y * 32767.0f), -32767, 32767);
            qz = (short)Mathf.Clamp(Mathf.RoundToInt(z * 32767.0f), -32767, 32767);
        }

        public static Quaternion DequantizeQuat(short qx, short qy, short qz)
        {
            float x = qx / 32767.0f;
            float y = qy / 32767.0f;
            float z = qz / 32767.0f;
            float sumSq = x * x + y * y + z * z;
            float w = sumSq >= 1.0f ? 0.0f : Mathf.Sqrt(1.0f - sumSq);
            float mag = Mathf.Sqrt(x * x + y * y + z * z + w * w);
            if (mag < 1e-6f) return Quaternion.identity;
            float inv = 1.0f / mag;
            return new Quaternion(x * inv, y * inv, z * inv, w * inv);
        }

        // ---- Little-endian primitive helpers (0 GC) ----
        public static void WriteI16(byte[] buf, int offset, short v)
        {
            buf[offset]     = (byte)(v & 0xFF);
            buf[offset + 1] = (byte)((v >> 8) & 0xFF);
        }

        public static void WriteU16(byte[] buf, int offset, ushort v)
        {
            buf[offset]     = (byte)(v & 0xFF);
            buf[offset + 1] = (byte)((v >> 8) & 0xFF);
        }

        public static short ReadI16(byte[] buf, int offset)
        {
            return (short)(buf[offset] | (buf[offset + 1] << 8));
        }

        public static ushort ReadU16(byte[] buf, int offset)
        {
            return (ushort)(buf[offset] | (buf[offset + 1] << 8));
        }

        public static void WriteSinglePose(byte[] buf, int offset, in LimenSinglePose pose)
        {
            WriteI16(buf, offset + 0, QuantizeMm(pose.Position.x));
            WriteI16(buf, offset + 2, QuantizeMm(pose.Position.y));
            WriteI16(buf, offset + 4, QuantizeMm(pose.Position.z));
            QuantizeQuat(pose.Rotation, out short qx, out short qy, out short qz);
            WriteI16(buf, offset + 6, qx);
            WriteI16(buf, offset + 8, qy);
            WriteI16(buf, offset + 10, qz);
        }

        public static LimenSinglePose ReadSinglePose(byte[] buf, int offset)
        {
            return new LimenSinglePose
            {
                Position = new Vector3(
                    DequantizeMm(ReadI16(buf, offset + 0)),
                    DequantizeMm(ReadI16(buf, offset + 2)),
                    DequantizeMm(ReadI16(buf, offset + 4))),
                Rotation = DequantizeQuat(
                    ReadI16(buf, offset + 6),
                    ReadI16(buf, offset + 8),
                    ReadI16(buf, offset + 10))
            };
        }

        public static void WriteGiantPose(byte[] buf, int offset, in LimenGiantPose gp)
        {
            WriteSinglePose(buf, offset + 0, in gp.Head);
            WriteSinglePose(buf, offset + 12, in gp.LeftHand);
            WriteSinglePose(buf, offset + 24, in gp.RightHand);
        }

        public static LimenGiantPose ReadGiantPose(byte[] buf, int offset)
        {
            return new LimenGiantPose
            {
                Head = ReadSinglePose(buf, offset + 0),
                LeftHand = ReadSinglePose(buf, offset + 12),
                RightHand = ReadSinglePose(buf, offset + 24)
            };
        }

        // ---- 0x01 VR_POSE (44 bytes) ----
        public static int EncodeVrPose(byte[] dst, int offset, in LimenVrPosePacket pkt)
        {
            if (dst == null || offset + VrPosePacketBytes > dst.Length) return 0;
            dst[offset + 0] = MsgVrPose;
            dst[offset + 1] = pkt.Flags;
            dst[offset + 2] = pkt.WorldId;
            dst[offset + 3] = pkt.Door4LightCount;
            WriteU16(dst, offset + 4, pkt.Door4Progress);
            WriteU16(dst, offset + 6, pkt.Seq);
            WriteGiantPose(dst, offset + 8, in pkt.GiantPose);
            return VrPosePacketBytes;
        }

        public static bool TryDecodeVrPose(byte[] src, int offset, int length, out LimenVrPosePacket pkt)
        {
            pkt = default;
            if (src == null || offset < 0 || length < VrPosePacketBytes || offset > src.Length - VrPosePacketBytes || length > src.Length - offset) return false;
            if (src[offset] != MsgVrPose) return false;
            pkt.Flags = (byte)(src[offset + 1] & 0x7F);
            pkt.WorldId = src[offset + 2] <= 3 ? src[offset + 2] : (byte)0;
            pkt.Door4LightCount = src[offset + 3] <= 7 ? src[offset + 3] : (byte)7;
            ushort prog = ReadU16(src, offset + 4);
            pkt.Door4Progress = prog <= 1000 ? prog : (ushort)1000;
            pkt.Seq = ReadU16(src, offset + 6);
            pkt.GiantPose = ReadGiantPose(src, offset + 8);
            return true;
        }

        // ---- 0x02 WEB_FLY (12 bytes) ----
        public static int EncodeWebFly(byte[] dst, int offset, in LimenWebFlyPacket pkt)
        {
            if (dst == null || offset + WebFlyPacketBytes > dst.Length) return 0;
            dst[offset + 0] = MsgWebFly;
            dst[offset + 1] = pkt.Flags;
            WriteI16(dst, offset + 2, QuantizeMm(pkt.Position.x));
            WriteI16(dst, offset + 4, QuantizeMm(pkt.Position.y));
            WriteI16(dst, offset + 6, QuantizeMm(pkt.Position.z));
            dst[offset + 8] = pkt.Hue;
            dst[offset + 9] = pkt.SocketPref;
            WriteU16(dst, offset + 10, pkt.Seq);
            return WebFlyPacketBytes;
        }

        public static bool TryDecodeWebFly(byte[] src, int offset, int length, out LimenWebFlyPacket pkt)
        {
            pkt = default;
            if (src == null || offset < 0 || length < WebFlyPacketBytes || offset > src.Length - WebFlyPacketBytes || length > src.Length - offset) return false;
            if (src[offset] != MsgWebFly) return false;
            pkt.Flags = (byte)(src[offset + 1] & (FireflyFlagPulseGlow | FireflyFlagDockAtDoor4 | FireflyFlagTouchLamp));
            pkt.Position = ClampAtticFireflyPosition(new Vector3(
                DequantizeMm(ReadI16(src, offset + 2)),
                DequantizeMm(ReadI16(src, offset + 4)),
                DequantizeMm(ReadI16(src, offset + 6))));
            pkt.Hue = src[offset + 8];
            byte sock = src[offset + 9];
            pkt.SocketPref = (sock < 7 || sock == 255) ? sock : (byte)255;
            pkt.Seq = ReadU16(src, offset + 10);
            return true;
        }

        // ---- 0x10 SNAP_FOR_WEB (48..208 bytes) ----
        public static int EncodeSnapForWeb(byte[] dst, int offset, in LimenSnapForWebPacket header, LimenFireflyState[] fireflies, int fireflyCount)
        {
            int count = Mathf.Clamp(fireflyCount, 0, MaxFirefliesForWeb);
            if (fireflies != null && count > fireflies.Length) count = fireflies.Length;
            int totalBytes = SnapForWebHeaderBytes + count * FireflyWireBytes;
            if (dst == null || offset + totalBytes > dst.Length) return 0;

            dst[offset + 0] = MsgSnapForWeb;
            dst[offset + 1] = header.Mode;
            WriteU16(dst, offset + 2, header.OnlineCount);
            dst[offset + 4] = header.Door4LightCount;
            dst[offset + 5] = header.Flags;
            WriteU16(dst, offset + 6, header.Door4Progress);
            dst[offset + 8] = header.WorldId;
            dst[offset + 9] = (byte)count;
            WriteU16(dst, offset + 10, header.EchoTotal);
            WriteGiantPose(dst, offset + 12, in header.GiantPose);

            int cursor = offset + SnapForWebHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                WriteI16(dst, cursor + 0, QuantizeMm(fireflies[i].Position.x));
                WriteI16(dst, cursor + 2, QuantizeMm(fireflies[i].Position.y));
                WriteI16(dst, cursor + 4, QuantizeMm(fireflies[i].Position.z));
                dst[cursor + 6] = fireflies[i].Flags;
                dst[cursor + 7] = fireflies[i].Hue;
                cursor += FireflyWireBytes;
            }
            return totalBytes;
        }

        public static bool TryDecodeSnapForWeb(byte[] src, int offset, int length, out LimenSnapForWebPacket header, LimenFireflyState[] dstFireflies, out int decodedCount)
        {
            header = default;
            decodedCount = 0;
            if (src == null || offset < 0 || length < SnapForWebHeaderBytes || offset > src.Length - SnapForWebHeaderBytes || length > src.Length - offset) return false;
            if (src[offset] != MsgSnapForWeb) return false;

            byte rawMode = src[offset + 1];
            header.Mode = rawMode <= 2 ? rawMode : (byte)0;
            header.OnlineCount = ReadU16(src, offset + 2);
            header.Door4LightCount = src[offset + 4] <= 7 ? src[offset + 4] : (byte)7;
            header.Flags = (byte)(src[offset + 5] & 0x7F);
            ushort prog = ReadU16(src, offset + 6);
            header.Door4Progress = prog <= 1000 ? prog : (ushort)1000;
            header.WorldId = src[offset + 8] <= 3 ? src[offset + 8] : (byte)0;
            header.FireflyCount = src[offset + 9];
            header.EchoTotal = ReadU16(src, offset + 10);
            header.GiantPose = ReadGiantPose(src, offset + 12);

            if (header.FireflyCount > MaxFirefliesForWeb) return false;
            int expectedBytes = SnapForWebHeaderBytes + header.FireflyCount * FireflyWireBytes;
            if (length < expectedBytes) return false;

            int count = header.FireflyCount;
            if (dstFireflies != null) count = Mathf.Min(count, dstFireflies.Length);

            int cursor = offset + SnapForWebHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                if (dstFireflies != null)
                {
                    dstFireflies[i].Position = ClampAtticFireflyPosition(new Vector3(
                        DequantizeMm(ReadI16(src, cursor + 0)),
                        DequantizeMm(ReadI16(src, cursor + 2)),
                        DequantizeMm(ReadI16(src, cursor + 4))));
                    dstFireflies[i].Flags = (byte)(src[cursor + 6] & (FireflyFlagPulseGlow | FireflyFlagDockAtDoor4 | FireflyFlagTouchLamp));
                    dstFireflies[i].Hue = src[cursor + 7];
                }
                cursor += FireflyWireBytes;
            }
            decodedCount = count;
            return true;
        }

        // ---- 0x11 SNAP_FOR_VR (8..392 bytes) ----
        public static int EncodeSnapForVr(byte[] dst, int offset, in LimenSnapForVrHeader header, LimenFireflyState[] fireflies, int fireflyCount)
        {
            int count = Mathf.Clamp(fireflyCount, 0, MaxFirefliesForVr);
            if (fireflies != null && count > fireflies.Length) count = fireflies.Length;
            int totalBytes = SnapForVrHeaderBytes + count * FireflyWireBytes;
            if (dst == null || offset + totalBytes > dst.Length) return 0;

            dst[offset + 0] = MsgSnapForVr;
            dst[offset + 1] = (byte)count;
            WriteU16(dst, offset + 2, header.TotalWebCount);
            WriteU16(dst, offset + 4, header.SwarmDensity);
            dst[offset + 6] = header.Door4WebLights;
            dst[offset + 7] = header.LampPulseSeq;

            int cursor = offset + SnapForVrHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                WriteI16(dst, cursor + 0, QuantizeMm(fireflies[i].Position.x));
                WriteI16(dst, cursor + 2, QuantizeMm(fireflies[i].Position.y));
                WriteI16(dst, cursor + 4, QuantizeMm(fireflies[i].Position.z));
                dst[cursor + 6] = fireflies[i].Flags;
                dst[cursor + 7] = fireflies[i].Hue;
                cursor += FireflyWireBytes;
            }
            return totalBytes;
        }

        public static bool TryDecodeSnapForVr(byte[] src, int offset, int length, out LimenSnapForVrHeader header, LimenFireflyState[] dstFireflies, out int decodedCount)
        {
            header = default;
            decodedCount = 0;
            if (src == null || offset < 0 || length < SnapForVrHeaderBytes || offset > src.Length - SnapForVrHeaderBytes || length > src.Length - offset) return false;
            if (src[offset] != MsgSnapForVr) return false;

            header.FireflyCount = src[offset + 1];
            header.TotalWebCount = ReadU16(src, offset + 2);
            ushort density = ReadU16(src, offset + 4);
            header.SwarmDensity = density <= 1000 ? density : (ushort)1000;
            header.Door4WebLights = src[offset + 6] <= 7 ? src[offset + 6] : (byte)7;
            header.LampPulseSeq = src[offset + 7];

            if (header.FireflyCount > MaxFirefliesForVr) return false;
            int expectedBytes = SnapForVrHeaderBytes + header.FireflyCount * FireflyWireBytes;
            if (length < expectedBytes) return false;

            int count = header.FireflyCount;
            if (dstFireflies != null) count = Mathf.Min(count, dstFireflies.Length);

            int cursor = offset + SnapForVrHeaderBytes;
            for (int i = 0; i < count; i++)
            {
                if (dstFireflies != null)
                {
                    dstFireflies[i].Position = ClampAtticFireflyPosition(new Vector3(
                        DequantizeMm(ReadI16(src, cursor + 0)),
                        DequantizeMm(ReadI16(src, cursor + 2)),
                        DequantizeMm(ReadI16(src, cursor + 4))));
                    dstFireflies[i].Flags = (byte)(src[cursor + 6] & (FireflyFlagPulseGlow | FireflyFlagDockAtDoor4 | FireflyFlagTouchLamp));
                    dstFireflies[i].Hue = src[cursor + 7];
                }
                cursor += FireflyWireBytes;
            }
            decodedCount = count;
            return true;
        }

        /// <summary>
        /// Maps wire hue byte (0..255) to curated warm gold / amber / ivory / celestial-blue starlight palette
        /// (never garish neon, matches LIMEN's handcrafted watercolor-architectural aesthetic).
        /// </summary>
        public static Color HueToStarlightColor(byte hue)
        {
            float t = hue / 255.0f;
            if (t < 0.35f)
            {
                // Warm antique gold -> honey amber
                return Color.Lerp(new Color(0.96f, 0.84f, 0.50f, 1f), new Color(0.95f, 0.67f, 0.36f, 1f), t / 0.35f);
            }
            if (t < 0.70f)
            {
                // Honey amber -> warm alabaster ivory
                return Color.Lerp(new Color(0.95f, 0.67f, 0.36f, 1f), new Color(0.98f, 0.94f, 0.84f, 1f), (t - 0.35f) / 0.35f);
            }
            // Warm ivory -> soft celestial starlight aqua
            return Color.Lerp(new Color(0.98f, 0.94f, 0.84f, 1f), new Color(0.64f, 0.86f, 0.96f, 1f), (t - 0.70f) / 0.30f);
        }
    }
}

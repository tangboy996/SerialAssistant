using System;

namespace SerialAssistant
{
    /// <summary>校验算法基类。</summary>
    public abstract class checkBase
    {
        /// <summary>下拉框显示的名称。</summary>
        public abstract string Name { get; }

        /// <summary>根据原始数据计算附加的校验字节。</summary>
        public abstract byte[] GetCheckBytes(byte[] data);

        public override string ToString()
        {
            return Name;
        }
    }

    public class checkNoneCheck : checkBase
    {
        public override string Name
        {
            get { return "无校验"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            return new byte[0];
        }
    }

    public class CheckSum16 : checkBase
    {
        public override string Name
        {
            get { return "校验和-16"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int sum = 0;
            foreach (byte b in data) sum += b;
            // 与原程序一致：低字节在前
            return new byte[] { (byte)sum, (byte)(sum >> 8) };
        }
    }

    public class CheckSum32 : checkBase
    {
        public override string Name
        {
            get { return "校验和-32"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int sum = 0;
            foreach (byte b in data) sum += b;
            // 与原程序一致：低字节在前
            return new byte[] { (byte)sum, (byte)(sum >> 8), (byte)(sum >> 16), (byte)(sum >> 24) };
        }
    }

    public class CheckSum8 : checkBase
    {
        public override string Name
        {
            get { return "校验和-8"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int sum = 0;
            foreach (byte b in data) sum += b;
            return new byte[] { (byte)sum };
        }
    }

    /// <summary>放电仪：CCITT 结果取反。</summary>
    public class CRC16CCITT_NEG : checkBase
    {
        public override string Name
        {
            get { return "放电仪"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int crc = Crc16Ccitt(data);
            crc = (~crc) & 0xFFFF;
            // 与原程序一致：放电仪的校验码高字节在前
            return new byte[] { (byte)(crc >> 8), (byte)crc };
        }

        internal static int Crc16Ccitt(byte[] data)
        {
            int crc = 0xFFFF;
            foreach (byte b in data)
            {
                crc ^= (b << 8);
                for (int i = 0; i < 8; i++)
                {
                    if ((crc & 0x8000) != 0) crc = ((crc << 1) ^ 0x1021) & 0xFFFF;
                    else crc = (crc << 1) & 0xFFFF;
                }
            }
            return crc;
        }
    }

    public class CRC16CCITT : checkBase
    {
        public override string Name
        {
            get { return "CRC16CCITT"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int crc = CRC16CCITT_NEG.Crc16Ccitt(data);
            // 与原程序一致：低字节在前
            return new byte[] { (byte)crc, (byte)(crc >> 8) };
        }
    }

    public class CRC16RTU : checkBase
    {
        public override string Name
        {
            get { return "CRC16RTU"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            int crc = 0xFFFF;
            foreach (byte b in data)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++)
                {
                    if ((crc & 0x0001) != 0) crc = ((crc >> 1) ^ 0xA001) & 0xFFFF;
                    else crc = (crc >> 1) & 0xFFFF;
                }
            }
            return new byte[] { (byte)crc, (byte)(crc >> 8) };
        }
    }

    /// <summary>
    /// 触摸屏：跳过开头的 4 字节帧头（EB 90 EB 90），对剩余字节按 CRC16/MODBUS 计算，结果低字节在前。
    /// 例：EB 90 EB 90 07 00 10 01 02 08 05 → 校验 CB FC。
    /// </summary>
    public class TouchScreenCheck : checkBase
    {
        public override string Name
        {
            get { return "触摸屏"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            if (data == null || data.Length == 0) return new byte[0];

            int crc = 0xFFFF;
            int start = data.Length >= 4 ? 4 : 0;   // 4 字节帧头不参与校验
            for (int k = start; k < data.Length; k++)
            {
                crc ^= data[k];
                for (int i = 0; i < 8; i++)
                {
                    if ((crc & 0x0001) != 0) crc = ((crc >> 1) ^ 0xA001) & 0xFFFF;
                    else crc = (crc >> 1) & 0xFFFF;
                }
            }
            return new byte[] { (byte)crc, (byte)(crc >> 8) };
        }
    }

    /// <summary>自定义校验的参数。</summary>
    public class CustomCheckParams
    {
        public int width = 16;          // 校验宽度：8 或 16 位
        public int poly = 0x8005;       // 多项式
        public int init = 0xFFFF;       // 初值
        public int xorout = 0x0000;     // 结果异或值
        public bool refin = false;      // 输入反射
        public bool refout = false;     // 输出反射
        public int skipBytes = 4;       // 跳过开头的字节数
        public bool bigEndian = false;  // false：低字节在前；true：高字节在前
    }

    /// <summary>自定义校验：按参数计算，界面里可随时调整。</summary>
    public class CustomCheck : checkBase
    {
        public readonly CustomCheckParams p = new CustomCheckParams();

        public override string Name
        {
            get { return "自定义"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            return Compute(data, p);
        }

        /// <summary>按给定参数计算校验字节。</summary>
        public static byte[] Compute(byte[] data, CustomCheckParams p)
        {
            if (data == null || p == null || data.Length == 0) return new byte[0];

            int width = p.width == 8 ? 8 : 16;
            int mask = width == 16 ? 0xFFFF : 0x00FF;
            int topBit = 1 << (width - 1);
            int poly = p.poly & mask;
            int crc = p.init & mask;

            int start = p.skipBytes > 0 ? Math.Min(p.skipBytes, data.Length) : 0;
            for (int k = start; k < data.Length; k++)
            {
                int b = data[k];
                if (p.refin) b = Reverse8(b);
                crc ^= b << (width - 8);
                for (int i = 0; i < 8; i++)
                {
                    if ((crc & topBit) != 0) crc = ((crc << 1) ^ poly) & mask;
                    else crc = (crc << 1) & mask;
                }
            }

            if (p.refout) crc = ReverseBits(crc, width);
            crc ^= p.xorout & mask;

            if (width == 8) return new byte[] { (byte)crc };
            return p.bigEndian
                ? new byte[] { (byte)(crc >> 8), (byte)crc }
                : new byte[] { (byte)crc, (byte)(crc >> 8) };
        }

        private static int Reverse8(int b)
        {
            int r = 0;
            for (int i = 0; i < 8; i++) { r = (r << 1) | (b & 1); b >>= 1; }
            return r;
        }

        private static int ReverseBits(int v, int width)
        {
            int r = 0;
            for (int i = 0; i < width; i++) { r = (r << 1) | (v & 1); v >>= 1; }
            return r;
        }
    }

    public class CRC8 : checkBase
    {
        public override string Name
        {
            get { return "CRC8"; }
        }

        public override byte[] GetCheckBytes(byte[] data)
        {
            byte crc = 0x00;
            foreach (byte b in data)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++)
                {
                    // 与原程序一致：多项式 0x31（MSB 先行），初值 0x00
                    if ((crc & 0x80) != 0) crc = (byte)((crc << 1) ^ 0x31);
                    else crc = (byte)(crc << 1);
                }
            }
            return new byte[] { crc };
        }
    }
}

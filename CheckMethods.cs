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

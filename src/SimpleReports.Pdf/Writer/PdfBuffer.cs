using System;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>A growing byte buffer with the few formats PDF syntax needs, without a string or an allocation per number.</summary>
    internal sealed class PdfBuffer
    {
        /// <summary>Numbers have three decimals: 0.001 pt is far below what a printer or a viewer shows.</summary>
        private const uint Scale = 1000;

        private byte[] _data;

        public PdfBuffer(int capacity)
        {
            _data = new byte[capacity];
        }

        /// <summary>The bytes; valid up to <see cref="Length"/> and only until the next write.</summary>
        public byte[] Data => _data;
        public int Length { get; private set; }

        public void Clear() => Length = 0;

        /// <summary>Makes room for <paramref name="count"/> more bytes.</summary>
        public void Reserve(int count)
        {
            if (Length + count > _data.Length) Array.Resize(ref _data, Math.Max(_data.Length * 2, Length + count));
        }

        public PdfBuffer Byte(byte value)
        {
            Reserve(1);
            _data[Length++] = value;
            return this;
        }

        public PdfBuffer Bytes(byte[] data, int length) => Bytes(data, 0, length);

        public PdfBuffer Bytes(byte[] data, int offset, int length)
        {
            Reserve(length);
            Buffer.BlockCopy(data, offset, _data, Length, length);
            Length += length;
            return this;
        }

        /// <summary>PDF syntax; ASCII only.</summary>
        public PdfBuffer Text(string ascii)
        {
            Reserve(ascii.Length);
            byte[] d = _data;
            int p = Length;
            for (int i = 0; i < ascii.Length; i++) d[p++] = (byte)ascii[i];
            Length = p;
            return this;
        }

        public PdfBuffer Integer(long value)
        {
            Reserve(20);
            if (value < 0)
            {
                _data[Length++] = (byte)'-';
                value = -value;
            }
            if (value <= int.MaxValue)
            {
                Digits((uint)value);
                return this;
            }
            Integer(value / 1000000000);
            Reserve(9);
            uint rest = (uint)(value % 1000000000);
            for (int p = Length + 8; p >= Length; p--)
            {
                _data[p] = (byte)('0' + rest % 10);
                rest /= 10;
            }
            Length += 9;
            return this;
        }

        /// <summary>In 32 bits: the hosts are x86 processes, where a 64-bit division is a slow function call.</summary>
        private void Digits(uint value)
        {
            int digits = 1;
            for (uint limit = 10; value >= limit; limit *= 10)
                if (++digits == 10) break;
            byte[] d = _data;
            for (int p = Length + digits - 1; p >= Length; p--)
            {
                uint tenth = value / 10;
                d[p] = (byte)('0' + (value - tenth * 10));
                value = tenth;
            }
            Length += digits;
        }

        /// <summary>A value in thousandths, as <see cref="Thousandths(long)"/> writes it.</summary>
        public static long ToThousandths(double value)
        {
            if (double.IsNaN(value) || Math.Abs(value) > 1e12) throw new ArgumentOutOfRangeException(nameof(value), "Not a PDF number.");
            return (long)Math.Round(value * Scale, MidpointRounding.AwayFromZero);
        }

        /// <summary>A number with at most three decimals and no trailing zeros. The same on every runtime (AD29).</summary>
        public PdfBuffer Number(double value) => Thousandths(ToThousandths(value));

        public PdfBuffer Thousandths(long value)
        {
            Reserve(24);
            byte[] d = _data;
            if (value < 0)
            {
                d[Length++] = (byte)'-';
                value = -value;
            }
            uint fraction;
            if (value <= int.MaxValue)
            {
                uint v = (uint)value, whole = v / Scale;
                fraction = v - whole * Scale;
                Digits(whole);
            }
            else
            {
                fraction = (uint)(value % Scale);
                Integer(value / Scale);
                Reserve(4);
                d = _data;
            }
            if (fraction == 0) return this;
            d[Length++] = (byte)'.';
            uint tenths = fraction / 100, hundredths = fraction / 10;
            d[Length++] = (byte)('0' + tenths);
            if (fraction == tenths * 100) return this;
            d[Length++] = (byte)('0' + (hundredths - tenths * 10));
            if (fraction == hundredths * 10) return this;
            d[Length++] = (byte)('0' + (fraction - hundredths * 10));
            return this;
        }

        /// <summary>Four hexadecimal digits.</summary>
        public PdfBuffer Hex4(int value)
        {
            Reserve(4);
            for (int shift = 12; shift >= 0; shift -= 4)
            {
                int digit = (value >> shift) & 15;
                _data[Length++] = (byte)(digit < 10 ? '0' + digit : 'A' + digit - 10);
            }
            return this;
        }

        /// <summary>A byte inside a literal string "( … )".</summary>
        public void StringByte(int value)
        {
            Reserve(2);
            switch (value)
            {
                case '(':
                case ')':
                case '\\':
                    _data[Length++] = (byte)'\\';
                    _data[Length++] = (byte)value;
                    break;
                case '\r':   // a reader takes a bare CR for a line feed
                    _data[Length++] = (byte)'\\';
                    _data[Length++] = (byte)'r';
                    break;
                default:
                    _data[Length++] = (byte)value;
                    break;
            }
        }

        /// <summary>Whether <see cref="TextString"/> writes the text as it is.</summary>
        public static bool IsAscii(string value)
        {
            foreach (char c in value) if (c < ' ' || c > '~') return false;
            return true;
        }

        /// <summary>A text string: literal when it is printable ASCII, otherwise UTF-16 in hexadecimal digits.</summary>
        public PdfBuffer TextString(string value)
        {
            if (IsAscii(value))
            {
                Byte((byte)'(');
                foreach (char c in value) StringByte(c);
                return Byte((byte)')');
            }
            Text("<FEFF");
            foreach (char c in value) Hex4(c);
            return Byte((byte)'>');
        }

        /// <summary>A name, with "#xx" for the characters PDF syntax does not allow in one.</summary>
        public PdfBuffer Name(string value)
        {
            Byte((byte)'/');
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(value))
            {
                if (b > ' ' && b <= '~' && "#/()<>[]{}%".IndexOf((char)b) < 0) Byte(b);
                else Byte((byte)'#').Hex2(b);
            }
            return this;
        }

        private void Hex2(int value)
        {
            const string Digits = "0123456789ABCDEF";
            Byte((byte)Digits[value >> 4]);
            Byte((byte)Digits[value & 15]);
        }

        public PdfBuffer Reference(int id) => Integer(id).Text(" 0 R");
    }
}

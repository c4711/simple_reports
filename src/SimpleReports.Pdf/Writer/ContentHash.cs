using System;
using System.Security.Cryptography;
using System.Text;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// The document ID (PW-F05): SHA-256 over the uncompressed content, fed while the file is written. Every part has a
    /// length prefix, so moving a byte from one part to the next changes the ID.
    /// </summary>
    internal sealed class ContentHash : IDisposable
    {
        private readonly SHA256 _sha = SHA256.Create();
        private readonly byte[] _prefix = new byte[4];

        public void Add(byte[] data, int length)
        {
            for (int i = 0; i < 4; i++) _prefix[i] = (byte)(length >> (8 * i));
            _sha.TransformBlock(_prefix, 0, 4, null, 0);
            _sha.TransformBlock(data, 0, length, null, 0);
        }

        public void Add(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            Add(bytes, bytes.Length);
        }

        public byte[] Finish()
        {
            _sha.TransformFinalBlock(_prefix, 0, 0);
            return _sha.Hash!;
        }

        public void Dispose() => _sha.Dispose();
    }
}

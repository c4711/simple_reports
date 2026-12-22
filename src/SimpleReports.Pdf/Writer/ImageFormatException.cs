using System;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>The image cannot be used (SR5013); the message completes "The image file … cannot be used in a PDF: ".</summary>
    internal sealed class ImageFormatException : Exception
    {
        public ImageFormatException(string reason) : base(reason) { }

        public static ImageFormatException Damaged(string what) => new ImageFormatException("it is damaged (" + what + ").");
    }
}

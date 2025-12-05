using System;
using System.Runtime.InteropServices;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.Imaging.Codec;
using FellowOakDicom.IO.Buffer;

namespace JpeglsDicomDecodeTest
{
    /// <summary>
    /// JPEG-LS解码器 - 支持多种解码方式
    /// </summary>
    public class JpegLsDecoder
    {
        /// <summary>
        /// 解码方式枚举
        /// </summary>
        public enum DecoderType
        {
            /// <summary>
            /// 使用自定义的 vcp-utility-win.dll
            /// </summary>
            Native,
            
            /// <summary>
            /// 使用 fo-dicom.Codecs (CharLS)
            /// </summary>
            FoDicom
        }

        /// <summary>
        /// 当前使用的解码器类型，默认使用 fo-dicom
        /// </summary>
        public static DecoderType CurrentDecoder { get; set; } = DecoderType.FoDicom;

        // DLL导入 (用于 Native 模式)
        [DllImport("vcp-utility-win.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int decode_jpegls(IntPtr buffer, int len, IntPtr pixelData);

        /// <summary>
        /// 解码JPEG-LS数据
        /// </summary>
        /// <param name="jpeglsData">JPEG-LS编码的数据</param>
        /// <param name="width">图像宽度</param>
        /// <param name="height">图像高度</param>
        /// <param name="bitsStored">位深度</param>
        /// <returns>解码后的像素数据</returns>
        public static byte[] Decode(byte[] jpeglsData, int width, int height, int bitsStored)
        {
            return CurrentDecoder switch
            {
                DecoderType.FoDicom => DecodeWithFoDicom(jpeglsData, width, height, bitsStored),
                DecoderType.Native => DecodeWithNative(jpeglsData, width, height, bitsStored),
                _ => throw new NotSupportedException($"Decoder type {CurrentDecoder} is not supported")
            };
        }

        /// <summary>
        /// 使用 fo-dicom.Codecs 解码 JPEG-LS 数据
        /// </summary>
        private static byte[] DecodeWithFoDicom(byte[] jpeglsData, int width, int height, int bitsStored)
        {
            if (jpeglsData == null || jpeglsData.Length == 0)
                throw new ArgumentException("JPEG-LS data cannot be null or empty", nameof(jpeglsData));

            // 确保 fo-dicom 编解码器已注册
            EnsureCodecsRegistered();

            // 计算输出缓冲区大小
            int bytesPerPixel = (bitsStored + 7) / 8;
            int bitsAllocated = bytesPerPixel * 8;

            // 设置传输语法为 JPEG-LS Lossless
            var compressedSyntax = DicomTransferSyntax.JPEGLSLossless;

            // 创建一个临时的 DICOM Dataset 用于解码
            var dataset = new DicomDataset(compressedSyntax)
            {
                { DicomTag.Rows, (ushort)height },
                { DicomTag.Columns, (ushort)width },
                { DicomTag.BitsAllocated, (ushort)bitsAllocated },
                { DicomTag.BitsStored, (ushort)bitsStored },
                { DicomTag.HighBit, (ushort)(bitsStored - 1) },
                { DicomTag.PixelRepresentation, (ushort)0 }, // Unsigned
                { DicomTag.SamplesPerPixel, (ushort)1 },
                { DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value },
                { DicomTag.NumberOfFrames, 1 },
                { DicomTag.PlanarConfiguration, (ushort)0 }
            };

            // 使用 DicomPixelData 创建压缩的像素数据
            var pixelData = DicomPixelData.Create(dataset, true);
            pixelData.AddFrame(new MemoryByteBuffer(jpeglsData));

            try
            {
                // 使用 fo-dicom 的转码功能解压
                var transcoder = new DicomTranscoder(compressedSyntax, DicomTransferSyntax.ExplicitVRLittleEndian);
                var decompressedDataset = transcoder.Transcode(dataset);

                // 提取解码后的像素数据
                var decompressedPixelData = DicomPixelData.Create(decompressedDataset);
                var frame = decompressedPixelData.GetFrame(0);
                
                return frame.Data;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"fo-dicom JPEG-LS decoding failed: {ex.Message}", ex);
            }
        }

        /// <summary>
        /// 使用原生 DLL 解码 JPEG-LS 数据
        /// </summary>
        private static byte[] DecodeWithNative(byte[] jpeglsData, int width, int height, int bitsStored)
        {
            if (jpeglsData == null || jpeglsData.Length == 0)
                throw new ArgumentException("JPEG-LS data cannot be null or empty", nameof(jpeglsData));

            // 计算输出缓冲区大小
            int bytesPerPixel = (bitsStored + 7) / 8;
            int outputSize = width * height * bytesPerPixel;
            byte[] pixelData = new byte[outputSize];

            // 固定内存地址，防止GC移动
            GCHandle jpeglsHandle = GCHandle.Alloc(jpeglsData, GCHandleType.Pinned);
            GCHandle pixelHandle = GCHandle.Alloc(pixelData, GCHandleType.Pinned);

            try
            {
                // 调用DLL函数
                int result = decode_jpegls(
                    jpeglsHandle.AddrOfPinnedObject(),
                    jpeglsData.Length,
                    pixelHandle.AddrOfPinnedObject()
                );

                if (result != 0)
                {
                    throw new InvalidOperationException($"JPEG-LS decoding failed with error code: {result}\n" +
                        GetErrorMessage(result));
                }

                return pixelData;
            }
            finally
            {
                // 释放固定的内存
                if (jpeglsHandle.IsAllocated)
                    jpeglsHandle.Free();
                if (pixelHandle.IsAllocated)
                    pixelHandle.Free();
            }
        }

        private static bool _codecsRegistered = false;
        private static readonly object _lock = new object();

        /// <summary>
        /// 确保 fo-dicom 编解码器已注册
        /// </summary>
        private static void EnsureCodecsRegistered()
        {
            if (_codecsRegistered) return;

            lock (_lock)
            {
                if (_codecsRegistered) return;

                // 注册 fo-dicom.Codecs 提供的编解码器
                new DicomSetupBuilder()
                    .RegisterServices(s => s.AddFellowOakDicom().AddTranscoderManager<FellowOakDicom.Imaging.NativeCodec.NativeTranscoderManager>())
                    .Build();

                _codecsRegistered = true;
            }
        }

        /// <summary>
        /// 获取错误信息
        /// </summary>
        private static string GetErrorMessage(int errorCode)
        {
            return errorCode switch
            {
                0 => "Success",
                -1 => "Invalid buffer (buffer is null or len <= 0 or pixelData is null)",
                -2 => "Decoder creation failed",
                _ => "CharLS library internal error"
            };
        }
    }
}

using System;
using System.Runtime.InteropServices;

namespace JpeglsDicomDecodeTest
{
    /// <summary>
    /// JPEG-LS解码器DLL包装类
    /// </summary>
    public class JpegLsDecoder
    {
        // DLL导入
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

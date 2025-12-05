using System;
using System.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace JpeglsDicomDecodeTest
{
    /// <summary>
    /// PNG转换工具类
    /// </summary>
    public class PngConverter
    {
        /// <summary>
        /// 将16位灰度像素数据转换为PNG文件
        /// </summary>
        public static void SaveAs16BitPng(byte[] pixelData, int width, int height, string outputPath)
        {
            if (pixelData == null || pixelData.Length == 0)
                throw new ArgumentException("Pixel data cannot be null or empty", nameof(pixelData));

            if (pixelData.Length < width * height * 2)
                throw new ArgumentException("Pixel data size is insufficient for the specified dimensions");

            // 创建16位灰度图像
            using var image = new Image<L16>(width, height);

            // 填充像素数据
            int pixelIndex = 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    // 读取16位小端序像素值
                    ushort pixelValue = BitConverter.ToUInt16(pixelData, pixelIndex);
                    pixelIndex += 2;

                    // 设置像素
                    image[x, y] = new L16(pixelValue);
                }
            }

            // 保存为PNG
            image.SaveAsPng(outputPath);
            Console.WriteLine($"Saved: {outputPath}");
        }

        /// <summary>
        /// 将16位灰度像素数据转换为8位PNG文件（归一化显示）
        /// </summary>
        public static void SaveAs8BitPng(byte[] pixelData, int width, int height, string outputPath)
        {
            if (pixelData == null || pixelData.Length == 0)
                throw new ArgumentException("Pixel data cannot be null or empty", nameof(pixelData));

            if (pixelData.Length < width * height * 2)
                throw new ArgumentException("Pixel data size is insufficient for the specified dimensions");

            // 找到最小和最大像素值用于归一化
            ushort minValue = ushort.MaxValue;
            ushort maxValue = ushort.MinValue;

            for (int i = 0; i < width * height * 2; i += 2)
            {
                ushort value = BitConverter.ToUInt16(pixelData, i);
                if (value < minValue) minValue = value;
                if (value > maxValue) maxValue = value;
            }

            Console.WriteLine($"Pixel value range: {minValue} - {maxValue}");

            // 创建8位灰度图像
            using var image = new Image<L8>(width, height);

            // 填充归一化后的像素数据
            int pixelIndex = 0;
            float range = maxValue - minValue;
            if (range == 0) range = 1; // 避免除以零

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    // 读取16位像素值
                    ushort pixelValue = BitConverter.ToUInt16(pixelData, pixelIndex);
                    pixelIndex += 2;

                    // 归一化到0-255
                    byte normalized = (byte)((pixelValue - minValue) * 255.0f / range);

                    // 设置像素
                    image[x, y] = new L8(normalized);
                }
            }

            // 保存为PNG
            image.SaveAsPng(outputPath);
            Console.WriteLine($"Saved (normalized): {outputPath}");
        }

        /// <summary>
        /// 将多个帧保存为单个PNG文件（平铺显示）
        /// </summary>
        public static void SaveFramesAsTiledPng(
            List<byte[]> framePixelData,
            int frameWidth,
            int frameHeight,
            string outputPath,
            int tilesPerRow = 5)
        {
            if (framePixelData == null || framePixelData.Count == 0)
                throw new ArgumentException("Frame data cannot be null or empty");

            int frameCount = framePixelData.Count;
            int rows = (frameCount + tilesPerRow - 1) / tilesPerRow;
            int cols = Math.Min(frameCount, tilesPerRow);

            int outputWidth = cols * frameWidth;
            int outputHeight = rows * frameHeight;

            using var outputImage = new Image<L8>(outputWidth, outputHeight);

            // 先对每一帧进行归一化处理
            for (int frameIndex = 0; frameIndex < frameCount; frameIndex++)
            {
                var pixels = framePixelData[frameIndex];

                // 找到该帧的最小和最大值
                ushort minValue = ushort.MaxValue;
                ushort maxValue = ushort.MinValue;

                for (int i = 0; i < frameWidth * frameHeight * 2; i += 2)
                {
                    ushort value = BitConverter.ToUInt16(pixels, i);
                    if (value < minValue) minValue = value;
                    if (value > maxValue) maxValue = value;
                }

                float range = maxValue - minValue;
                if (range == 0) range = 1;

                // 计算该帧在输出图像中的位置
                int row = frameIndex / tilesPerRow;
                int col = frameIndex % tilesPerRow;
                int offsetX = col * frameWidth;
                int offsetY = row * frameHeight;

                // 填充该帧的像素
                int pixelIndex = 0;
                for (int y = 0; y < frameHeight; y++)
                {
                    for (int x = 0; x < frameWidth; x++)
                    {
                        ushort pixelValue = BitConverter.ToUInt16(pixels, pixelIndex);
                        pixelIndex += 2;

                        byte normalized = (byte)((pixelValue - minValue) * 255.0f / range);
                        outputImage[offsetX + x, offsetY + y] = new L8(normalized);
                    }
                }
            }

            outputImage.SaveAsPng(outputPath);
            Console.WriteLine($"Saved tiled image ({frameCount} frames, {cols}x{rows}): {outputPath}");
        }
    }
}

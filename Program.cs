using System;
using System.IO;
using JpeglsDicomDecodeTest;

namespace JpeglsDicomDecodeTest
{
    class Program
    {
        static void Main(string[]? args)
        {
            Console.WriteLine("=== Hologic SCO DICOM Parser ===");
            Console.WriteLine("Parse Hologic breast tomosynthesis SCO files and export frames as PNG\n");

            if (args == null || args.Length < 1)
            {
                PrintUsage();
                return;
            }

            string dicomFilePath = args[0];
            string baseOutputDirectory = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : "./output";
            
            string dicomFileName = Path.GetFileNameWithoutExtension(dicomFilePath);
            string outputDirectory = Path.Combine(baseOutputDirectory, dicomFileName);
            
            // 解析解码器选项
            foreach (var arg in args)
            {
                if (arg.Equals("--native", StringComparison.OrdinalIgnoreCase))
                {
                    JpegLsDecoder.CurrentDecoder = JpegLsDecoder.DecoderType.Native;
                }
                else if (arg.Equals("--fodicom", StringComparison.OrdinalIgnoreCase))
                {
                    JpegLsDecoder.CurrentDecoder = JpegLsDecoder.DecoderType.FoDicom;
                }
            }
            
            Console.WriteLine($"Using decoder: {JpegLsDecoder.CurrentDecoder}\n");

            // 检查文件是否存在
            if (!File.Exists(dicomFilePath))
            {
                Console.WriteLine($"Error: File not found: {dicomFilePath}");
                return;
            }

            // 创建输出目录
            Directory.CreateDirectory(outputDirectory);

            try
            {
                Console.WriteLine($"Processing: {dicomFilePath}");
                Console.WriteLine($"Output directory: {outputDirectory}\n");

                // 1. 解析Hologic DICOM文件
                Console.WriteLine("Step 1: Parsing Hologic DICOM file...");
                var frames = HologicMultiFrameDicomFileParser.ParseHologicMultiFrameDicom(
                    dicomFilePath,
                    useHighResolution: true
                );

                Console.WriteLine($"Successfully parsed {frames.Count} frames\n");

                // 2. 解码并保存每一帧
                Console.WriteLine("Step 2: Decoding and saving frames...");
                var decodedFrames = new List<byte[]>();

                for (int i = 0; i < frames.Count; i++)
                {
                    var frame = frames[i];
                    Console.WriteLine($"Processing frame {i + 1}/{frames.Count}:");
                    Console.WriteLine($"Dimensions: {frame.Width}x{frame.Height}");
                    Console.WriteLine($"Bits Stored: {frame.BitsStored}");
                    Console.WriteLine($"NEAR Value: {frame.NearValue}");
                    Console.WriteLine($"Pixel Spacing: {frame.PixelSpacing:F4}");
                    Console.WriteLine($"Slice Location: {frame.SliceLocation:F4}");

                    try
                    {
                        // 解码JPEG-LS数据
                        byte[] pixelData = JpegLsDecoder.Decode(
                            frame.JpegLsData,
                            frame.Width,
                            frame.Height,
                            frame.BitsStored
                        );

                        decodedFrames.Add(pixelData);

                        // 保存单帧PNG（8位归一化）
                        string framePngPath = Path.Combine(
                            outputDirectory,
                            $"frame_{i:D4}_normalized.png"
                        );
                        PngConverter.SaveAs8BitPng(
                            pixelData,
                            frame.Width,
                            frame.Height,
                            framePngPath
                        );
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  Error decoding frame {i}: {ex.Message}");
                    }
                }

                Console.WriteLine("\n=== Processing Complete! ===");
                Console.WriteLine($"Total frames processed: {decodedFrames.Count}/{frames.Count}");
                Console.WriteLine($"Output location: {Path.GetFullPath(outputDirectory)}");
            }
            catch (DllNotFoundException)
            {
                Console.WriteLine("\nError: jpegls-decoder.dll not found!");
                Console.WriteLine("Please ensure jpegls-decoder.dll is in the same directory as the executable.");
                Console.WriteLine("You can copy it from: d:\\vcp-utility\\output\\win\\jpegls-decoder.dll");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"\nError: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
            }

            if (!Console.IsInputRedirected)
            {
                Console.WriteLine("\nPress any key to exit...");
                Console.ReadKey();
            }
        }

        static void PrintUsage()
        {
            Console.WriteLine("USAGE:");
            Console.WriteLine("  hologic-sco-parser <dicom-file> [output-dir] [options]");
            Console.WriteLine();
            Console.WriteLine("ARGUMENTS:");
            Console.WriteLine("  <dicom-file>    Path to Hologic SCO DICOM file (.dcm)");
            Console.WriteLine("  [output-dir]    Output directory for PNG frames (default: ./output)");
            Console.WriteLine();
            Console.WriteLine("OPTIONS:");
            Console.WriteLine("  --fodicom       Use fo-dicom decoder (default)");
            Console.WriteLine("  --native        Use native jpegls-decoder.dll");
            Console.WriteLine();
            Console.WriteLine("EXAMPLES:");
            Console.WriteLine("  # Basic usage");
            Console.WriteLine("  hologic-sco-parser sample.dcm");
            Console.WriteLine();
            Console.WriteLine("  # Specify output directory");
            Console.WriteLine("  hologic-sco-parser sample.dcm ./frames");
            Console.WriteLine();
            Console.WriteLine("  # Use native decoder");
            Console.WriteLine("  hologic-sco-parser sample.dcm ./output --native");
            Console.WriteLine();
            Console.WriteLine("RUN FROM BUILD OUTPUT:");
            Console.WriteLine("  # After building, run the executable directly:");
            Console.WriteLine("  .\\bin\\Release\\net8.0\\hologic-sco-parser.exe sample.dcm ./output");
            Console.WriteLine();
            Console.WriteLine("REQUIREMENTS:");
            Console.WriteLine("  - jpegls-decoder.dll must be in the same directory as the executable");
            Console.WriteLine("  - Source: d:\\vcp-utility\\output\\win\\jpegls-decoder.dll");
        }
    }
}
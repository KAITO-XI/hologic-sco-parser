using System;
using System.IO;
using JpeglsDicomDecodeTest;

namespace JpeglsDicomDecodeTest
{
    class Program
    {
        static void Main(string[]? args)
        {
            Console.WriteLine("=== Hologic DICOM JPEG-LS Decoder Test ===\n");

            // 检查命令行参数
            if (args == null || args.Length < 1)
            {
                Console.WriteLine("Usage: jpegls-dicom-decode-test <dicom-file-path> [output-directory] [--native|--fodicom]");
                Console.WriteLine("\nOptions:");
                Console.WriteLine("  --native    Use native vcp-utility-win.dll decoder");
                Console.WriteLine("  --fodicom   Use fo-dicom.Codecs decoder (default)");
                Console.WriteLine("\nExample:");
                Console.WriteLine("  jpegls-dicom-decode-test sample.dcm");
                Console.WriteLine("  jpegls-dicom-decode-test sample.dcm ./output");
                Console.WriteLine("  jpegls-dicom-decode-test sample.dcm ./output --native");
                return;
            }
            
            string dicomFilePath = args[0];
            string outputDirectory = args.Length > 1 && !args[1].StartsWith("--") ? args[1] : "./output";
            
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
            // string dicomFilePath = "D:\\Series\\hologic-dicom\\Series 73100000 [MG - R MLO Tomosynthesis Reconstruction]\\1.3.6.1.4.1.5962.99.1.1509720609.285090952.1740971508257.61.0.dcm";
            // string outputDirectory =
            //     "D:\\Series\\hologic-dicom\\Series 73100000 [MG - R MLO Tomosynthesis Reconstruction]-convert";
            // JpegLsDecoder.CurrentDecoder = JpegLsDecoder.DecoderType.FoDicom;
            //
            // if(args != null && args.Length > 1)
            // {
            //     dicomFilePath = args[0];
            //     outputDirectory = args.Length > 1 ? args[1] : "./output";
            // }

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

                // 调试:检查DICOM标签
                Console.WriteLine("DEBUG: Checking DICOM tags...");
                var dicomFile = FellowOakDicom.DicomFile.Open(dicomFilePath);
                var dataset = dicomFile.Dataset;
                
                var manufacturer = dataset.GetSingleValueOrDefault(FellowOakDicom.DicomTag.Manufacturer, string.Empty);
                Console.WriteLine($"  Manufacturer: '{manufacturer}'");
                
                var tag7E011010 = new FellowOakDicom.DicomTag(0x7E01, 0x1010);
                var tag7E011011 = new FellowOakDicom.DicomTag(0x7E01, 0x1011);
                Console.WriteLine($"  Contains (7E01,1010): {dataset.Contains(tag7E011010)}");
                Console.WriteLine($"  Contains (7E01,1011): {dataset.Contains(tag7E011011)}");
                
                bool isHologic = manufacturer.Contains("HOLOGIC", StringComparison.OrdinalIgnoreCase);
                bool hasTag = dataset.Contains(tag7E011010) || dataset.Contains(tag7E011011);
                Console.WriteLine($"  Is Hologic: {isHologic}, Has Tag: {hasTag}");
                Console.WriteLine();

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

                        // 保存16位PNG（原始数据）- 每一帧都保存
                        // string frame16BitPath = Path.Combine(
                        //     outputDirectory,
                        //     $"frame_{i:D4}_16bit.png"
                        // );
                        // PngConverter.SaveAs16BitPng(
                        //     pixelData,
                        //     frame.Width,
                        //     frame.Height,
                        //     frame16BitPath
                        // );
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"  Error decoding frame {i}: {ex.Message}");
                    }
                }

                // 3. 创建平铺预览图
                // if (decodedFrames.Count > 0)
                // {
                //     Console.WriteLine("\nStep 3: Creating tiled preview...");
                //     string tiledPath = Path.Combine(outputDirectory, "all_frames_tiled.png");
                //     PngConverter.SaveFramesAsTiledPng(
                //         decodedFrames,
                //         frames[0].Width,
                //         frames[0].Height,
                //         tiledPath,
                //         tilesPerRow: 5
                //     );
                // }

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

            Console.WriteLine("\nPress any key to exit...");
            Console.ReadKey();
        }
    }
}
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using FellowOakDicom;

namespace JpeglsDicomDecodeTest
{
    /// <summary>
    /// Hologic多帧DICOM SCO解析器
    /// 用于解析Hologic乳腺断层合成DICOM文件中的私有像素数据
    /// </summary>
    public class HologicMultiFrameDicomFileParser
    {
        // Hologic私有组标识
        private const ushort HologicPrivateGroup = 0x7E01;
        private const string HologicPrivateCreator = "HOLOGIC, Inc.";
        private static bool _privateTagsRegistered = false;
        
        /// <summary>
        /// 注册Hologic私有标签到fo-dicom字典
        /// </summary>
        public static void RegisterHologicPrivateTags()
        {
            if (_privateTagsRegistered)
                return;
                
            // 创建私有字典条目
            var privateCreator = DicomDictionary.Default.GetPrivateCreator(HologicPrivateCreator);
            
            // 注册 7E01,1010 为 SQ (高分辨率序列)
            DicomDictionary.Default.Add(new DicomDictionaryEntry(
                new DicomTag(HologicPrivateGroup, 0x1010, privateCreator),
                "Full Resolution Pixel Data Sequence",
                "FullResolutionPixelDataSequence",
                DicomVM.VM_1,
                false,
                DicomVR.SQ
            ));
            
            // 注册 7E01,1011 为 SQ (低分辨率序列)
            DicomDictionary.Default.Add(new DicomDictionaryEntry(
                new DicomTag(HologicPrivateGroup, 0x1011, privateCreator),
                "Low Resolution Pixel Data Sequence",
                "LowResolutionPixelDataSequence",
                DicomVM.VM_1,
                false,
                DicomVR.SQ
            ));
            
            // 注册 7E01,1012 为 OB (像素数据)
            DicomDictionary.Default.Add(new DicomDictionaryEntry(
                new DicomTag(HologicPrivateGroup, 0x1012, privateCreator),
                "Imaging Data",
                "ImagingData",
                DicomVM.VM_1,
                false,
                DicomVR.OB
            ));
            
            _privateTagsRegistered = true;
            Console.WriteLine("Hologic private tags registered successfully.");
        }

        // SCO 数据的 SOP Class UID 不规范，不强制校验

        /// <summary>
        /// 检查是否为Hologic多帧DICOM文件
        /// </summary>
        public static bool IsHologicMultiFrameDicom(DicomDataset dataset)
        {
            return IsHologicMultiFrameDicom(dataset, out _);
        }

        /// <summary>
        /// 检查是否为Hologic多帧SCO DICOM文件，reason返回拒绝原因
        /// </summary>
        public static bool IsHologicMultiFrameDicom(DicomDataset dataset, out string reason)
        {
            reason = string.Empty;
            try
            {
                // 检查制造商
                var manufacturer = dataset.GetSingleValueOrDefault(DicomTag.Manufacturer, string.Empty);
                if (!manufacturer.Contains("HOLOGIC", StringComparison.OrdinalIgnoreCase))
                {
                    reason = $"Not a Hologic file (Manufacturer: '{manufacturer}')";
                    return false;
                }

                // 检查私有像素数据序列是否存在（SCO 的核心特征）
                var pixelDataTag = dataset.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1010, HologicPrivateCreator));
                var lowResTag = dataset.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1011, HologicPrivateCreator));

                if (!dataset.Contains(pixelDataTag) && !dataset.Contains(lowResTag))
                {
                    reason = "Hologic file but missing private pixel data sequence (7E01,1010 / 7E01,1011)";
                    return false;
                }

                return true;
            }
            catch
            {
                reason = "Failed to read DICOM tags";
                return false;
            }
        }

        /// <summary>
        /// 解析Hologic DICOM文件,提取所有帧的JPEG-LS数据
        /// </summary>
        public static List<HologicFrameData> ParseHologicMultiFrameDicom(string filePath, bool useHighResolution = true)
        {
            // 注册私有Tag
            RegisterHologicPrivateTags();
            
            var dicomFile = DicomFile.Open(filePath);
            var dataset = dicomFile.Dataset;

            if (!IsHologicMultiFrameDicom(dataset, out string rejectReason))
            {
                throw new InvalidOperationException($"Not a valid Hologic SCO file: {rejectReason}");
            }

            // 1. 使用fo-dicom标准方式获取私有标签
            var highResTag = dataset.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1010, HologicPrivateCreator));
            var lowResTag = dataset.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1011, HologicPrivateCreator));
            var pixelDataTag = dataset.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1012, HologicPrivateCreator));
            
            var sequenceTag = useHighResolution ? highResTag : lowResTag;
            if (!dataset.Contains(sequenceTag))
            {
                // 如果请求的分辨率不存在,尝试另一个
                sequenceTag = useHighResolution ? lowResTag : highResTag;
                if (!dataset.Contains(sequenceTag))
                {
                    throw new InvalidOperationException("No resolution data found");
                }
            }
            
            Console.WriteLine($"Using sequence tag: {sequenceTag}");

            // 2. 拼接私有数据
            var sequence = dataset.GetSequence(sequenceTag);
            var dataList = new List<byte>();
            
            Console.WriteLine($"Sequence contains {sequence.Items.Count} items");
            
            foreach (var item in sequence.Items)
            {
                // 在序列项中获取私有标签
                var itemPixelDataTag = item.GetPrivateTag(new DicomTag(HologicPrivateGroup, 0x1012, HologicPrivateCreator));
                if (item.Contains(itemPixelDataTag))
                {
                    var privateData = item.GetValues<byte>(itemPixelDataTag);
                    Console.WriteLine($"Item contains {privateData.Length} bytes");
                    dataList.AddRange(privateData);
                }
            }

            byte[] data = dataList.ToArray();
            if (data.Length == 0)
            {
                throw new InvalidOperationException("No private pixel data found");
            }

            Console.WriteLine($"Total data size: {data.Length} bytes");

            // 3. 提取元数据
            int frameCount = BitConverter.ToUInt16(data, 20);

            if (frameCount <= 1)
            {
                throw new InvalidOperationException(
                    $"Single-frame data (frameCount={frameCount}) is not supported. " +
                    "This parser is designed for multi-frame Hologic SCO data.");
            }

            int columns = BitConverter.ToUInt16(data, 24);
            int rows = BitConverter.ToUInt16(data, 28);
            byte bitsStored = data[32];
            byte nearValue = data[36];

            Console.WriteLine($"Frame Count: {frameCount}");
            Console.WriteLine($"Dimensions: {columns}x{rows}");
            Console.WriteLine($"Bits Stored: {bitsStored}");
            Console.WriteLine($"NEAR Value: {nearValue}");

            // 4. 构建JPEG-LS头
            byte[] jpeglsHeader = BuildJpegLsHeader(rows, columns, bitsStored, nearValue);

            // 5. 定位帧偏移 - 支持 TC 和 TV 两种格式
            int[] frameOffsets = LocateFrameOffsets(data, frameCount);

            // 6. 重构每一帧的JPEG-LS数据
            var frames = new List<HologicFrameData>();
            
            for (int i = 0; i < frameCount; i++)
            {
                int frameStart = frameOffsets[i];
                int frameEnd = frameOffsets[i + 1];
                int frameLength = frameEnd - frameStart;

                // 提取帧参数(从偏移40开始,每帧24字节)
                int paramOffset = 40 + i * 24;
                float pixelSpacing = BitConverter.ToSingle(data, paramOffset);
                float sliceLocation = BitConverter.ToSingle(data, paramOffset + 8);

                // 调试: 输出原始帧数据的前几个字节
                if (i == 0)
                {
                    Console.Write($"Frame {i} raw data starts with: ");
                    for (int j = 0; j < Math.Min(20, frameLength); j++)
                    {
                        Console.Write($"{data[frameStart + j]:X2} ");
                    }
                    Console.WriteLine();
                }

                // 构建完整的JPEG-LS帧数据
                byte[] frameData = new byte[jpeglsHeader.Length + frameLength + 2]; // +2 for EOI marker
                
                // 复制JPEG-LS头
                Array.Copy(jpeglsHeader, 0, frameData, 0, jpeglsHeader.Length);
                
                // 复制帧数据
                Array.Copy(data, frameStart, frameData, jpeglsHeader.Length, frameLength);
                
                // 添加EOI标记
                frameData[frameData.Length - 2] = 0xFF;
                frameData[frameData.Length - 1] = 0xD9;
                
                // 调试: 输出构建后的JPEG-LS数据的前几个字节
                if (i == 0)
                {
                    Console.Write($"Frame {i} JPEG-LS data starts with: ");
                    for (int j = 0; j < Math.Min(30, frameData.Length); j++)
                    {
                        Console.Write($"{frameData[j]:X2} ");
                    }
                    Console.WriteLine();
                }

                frames.Add(new HologicFrameData
                {
                    FrameNumber = i,
                    Width = columns,
                    Height = rows,
                    BitsStored = bitsStored,
                    NearValue = nearValue,
                    PixelSpacing = pixelSpacing,
                    SliceLocation = sliceLocation,
                    JpegLsData = frameData
                });
            }

            return frames;
        }

        /// <summary>
        /// 构建JPEG-LS标准文件头
        /// </summary>
        private static byte[] BuildJpegLsHeader(int rows, int columns, byte precision, byte nearValue)
        {
            return new byte[]
            {
                0xFF, 0xD8,                     // SOI: 图像起始
                0xFF, 0xF7,                     // SOF55: JPEG-LS帧起始
                0x00, 0x0B,                     // 标记段长度 = 11字节
                precision,                      // P: 精度
                (byte)(rows >> 8), (byte)rows,  // Y: 行数(大端序)
                (byte)(columns >> 8), (byte)columns, // X: 列数(大端序)
                0x01,                           // Nf: 组件数 = 1
                0x01,                           // C1: 组件ID = 1
                0x11,                           // 子采样: H1=1, V1=1
                0x00,                           // Tq1: 映射表索引 = 0
                0xFF, 0xDA,                     // SOS: 扫描起始
                0x00, 0x08,                     // 标记段长度 = 8字节
                0x01,                           // Ns: 扫描组件数 = 1
                0x01,                           // Ci: 组件ID = 1
                0x00,                           // Tm1: 映射表索引 = 0
                nearValue,                      // NEAR: 最大误差
                0x00,                           // ILV: 交织模式 = 0
                0x00                            // Al/Ah: 点变换 = 0
            };
        }

        /// <summary>
        /// TC 格式: offset table 在 data 末尾前 1024 字节的固定位置
        /// TV 格式: offset table 在 data 末尾，大小为 (frameCount+1)*4 字节
        /// 通过验证 offset 值的有效性来自动检测格式
        /// </summary>
        private static int[] LocateFrameOffsets(byte[] data, int frameCount)
        {
            int headerEnd = 40 + frameCount * 24;
            int entryCount = frameCount + 1;

            int tcTableStart = data.Length - 1024;
            if (TryReadOffsetTable(data, tcTableStart, entryCount, headerEnd, out int[] tcOffsets))
            {
                Console.WriteLine($"Offset table: TC format (at data.Length - 1024)");
                return tcOffsets;
            }

            int tvTableStart = data.Length - entryCount * 4;
            if (TryReadOffsetTable(data, tvTableStart, entryCount, headerEnd, out int[] tvOffsets))
            {
                Console.WriteLine($"Offset table: TV format (at data.Length - {entryCount * 4})");
                return tvOffsets;
            }

            throw new InvalidOperationException(
                $"Cannot locate frame offset table. Data length={data.Length}, frameCount={frameCount}. " +
                $"Tried TC (offset {tcTableStart}) and TV (offset {tvTableStart}).");
        }

        private static bool TryReadOffsetTable(byte[] data, int tableStart, int entryCount, int headerEnd, out int[] offsets)
        {
            offsets = Array.Empty<int>();
            if (tableStart < headerEnd || tableStart + entryCount * 4 > data.Length)
                return false;

            var candidate = new int[entryCount];
            for (int i = 0; i < entryCount; i++)
                candidate[i] = BitConverter.ToInt32(data, tableStart + i * 4);

            if (candidate[0] < headerEnd || candidate[0] >= data.Length)
                return false;

            for (int i = 1; i < entryCount; i++)
            {
                if (candidate[i] <= candidate[i - 1] || candidate[i] > data.Length)
                    return false;
                int frameSize = candidate[i] - candidate[i - 1];
                if (frameSize < 1000 || frameSize > data.Length)
                    return false;
            }

            offsets = candidate;
            return true;
        }
    }

    /// <summary>
    /// Hologic帧数据结构
    /// </summary>
    public class HologicFrameData
    {
        public int FrameNumber { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public byte BitsStored { get; set; }
        public byte NearValue { get; set; }
        public float PixelSpacing { get; set; }
        public float SliceLocation { get; set; }
        public byte[] JpegLsData { get; set; } = Array.Empty<byte>();
    }
}

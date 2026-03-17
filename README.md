# Hologic SCO DICOM Parser

Parse Hologic breast tomosynthesis SCO (Secondary Capture Object) files and export frames as PNG images.

## Quick Start

### 1. Build

```bash
dotnet build --configuration Release
```

### 2. Copy Dependencies

Copy `jpegls-decoder.dll` to the build output directory:

```bash
copy d:\vcp-utility\output\win\jpegls-decoder.dll .\bin\Release\net8.0\
```

### 3. Run

```bash
# Basic usage
.\bin\Release\net8.0\hologic-sco-parser.exe sample.dcm

# Specify output directory
.\bin\Release\net8.0\hologic-sco-parser.exe sample.dcm ./output

# Use native decoder
.\bin\Release\net8.0\hologic-sco-parser.exe sample.dcm ./output --native
```

### Usage

```
USAGE:
  hologic-sco-parser <dicom-file> [output-dir] [options]

ARGUMENTS:
  <dicom-file>    Path to Hologic SCO DICOM file (.dcm)
  [output-dir]    Output directory for PNG frames (default: ./output)

OPTIONS:
  --fodicom       Use fo-dicom decoder (default)
  --native        Use native jpegls-decoder.dll

REQUIREMENTS:
  - jpegls-decoder.dll must be in the same directory as the executable
  - Source: d:\vcp-utility\output\win\jpegls-decoder.dll
```

### Output

The tool generates PNG files for each frame in the output directory:

```
output/
└── sample/
    ├── frame_0000_normalized.png
    ├── frame_0001_normalized.png
    └── ...
```

---

## Updates
20260317：
1. 问题&现象
部分 Hologic SCO 数据解析失败——帧偏移表定位错误，导致输出图像全部损坏（花屏/全黑）。
根因分析：Hologic SCO 存在两种内部编码格式（TC / TV），二者的帧偏移表位置不同：
| 对比项 | TC 格式 | TV 格式 |
| --- | --- | --- |
| 私有标签 (7E01,1002) 值 | HLXS (48 4C 58 53) | HLXP (48 4C 58 50) |
| 二进制签名 (7E01,1012 首 8 字节) | GITT10TC | GITT10TV |
| 帧偏移表位置 | data.Length - 1024（固定） | data.Length - (frameCount+1)*4（动态） |
| 典型帧数 | 15 帧 | 30 帧 |
| 典型分辨率 | 2560×4096 | 1664×2048 |
原有代码硬编码使用 TC 策略（末尾前 1024 字节），遇到 TV 格式数据时偏移表读取位置错误。
2. 解决方案
新增 `LocateFrameOffsets()` + `TryReadOffsetTable()` 方法，实现 TC/TV 双策略自动检测：
- 优先尝试 TC 策略（data.Length - 1024）
- TC 验证失败则回退到 TV 策略（data.Length - (frameCount+1)*4）
- 验证逻辑：检查偏移值单调递增、范围合法、帧大小合理（>1000 字节）
- 两种策略均失败则抛出明确异常
兼容性测试结果（9 个文件）：8 个多帧文件全部成功（6 TC + 2 TV），1 个单帧文件正确拒绝。

---
20260130：
1. 问题&现象
解析失败，解析工具内部报错 DicomTag (7e01,1010) isn't a sequence
Bug直接原因：
对比项
可显示的数据
本数据
私有标签 (7E01,1010) VR
SQ被解析
SQ未被解析
下述dicom工具也是一样的情况，左边是原来能够正常解析的，右边是现在不能正常解析的数据。
进一步为啥这个新的数据，对应的(7E01,1010) 为啥没有被解析成SQ，不清楚原因。
[图片]
问题链条：
- fo-dicom 读取时，由于没有 Hologic 私有字典，将 VR=UN 的标签按 Unknown 类型解析，当代码调用 GetSequence() 时，因为实际类型是 DicomUnknown 而非 DicomSequence，导致失败。
2. 解决方案
在Hologic数据处理的代码中预先注册 Hologic 私有标签字典，让fodicom解析的时候能够预先知道(7E01,1010)当作SQ处理：
<dictionary creator="HOLOGIC, Inc.">
    <tag group="7E01" element="1010" vr="SQ" vm="1">Full Resolution Pixel Data Sequence</tag>
    <tag group="7E01" element="1011" vr="SQ" vm="1">Low Resolution Pixel Data Sequence</tag>
    <tag group="7E01" element="1012" vr="OB" vm="1">Imaging Data</tag>
</dictionary>

---
背景
Hologic SCO 数据
SCO（Secondary Capture Object，二次捕获对象）是 Hologic 乳腺断层合成设备生成的轻量化 DICOM 文件
关键特性：
- 体积：一组58张，2560*3328的SCO数据仅约50MB，远小于解压后的标准Dicom对象（约900MB）
- DicomTag特性：
  - 标准像素标签（7FE0,0010）仅存储了缩略图，对应的Row（7FE0,0010）和Col（7FE0,0011）的分辨率存储的也是缩略图的信息（例如425*266）
  - 大部分像素信息（frameCount，Row，Col，Bits Stored，NEAR值，像素间距、切片位置）存储在私有字节流中，
  - 像素数据采用 JPEG-LS 编码，但缺少标准 JPEG-LS 头，元数据（帧数、分辨率等）分散在私有字节流
解析原理
信息源（选读）
https://groups.google.com/g/comp.protocols.dicom/c/aMrgjrMtyVc 
At the breast tomosynthesis forum at the SIIM meeting last June, there was a discussion comparing the very large official BTO objects (~ 500 Meg) with the very much smaller Hologic secondary capture objects (SCOs ~30 Meg), which contain the pixel data in private data elements. As a result, I had a look to see if I could determine the encoding of those objects by comparing them with the decompressed versions (see http://www.dclunie.com/pixelmedimagearchive/upmcdigitalmammotomocollection/index.html for examples).

I rapidly concluded:

1. There are no JPEG markers or other clues to the format
2. There are features of both Huffman and run-length encoding
3. Both the Huffman and run-length encoding show adaptive behaviour
4. The intervals between successive decoded pixel values were mostly multiple of 9 (with a few 8s and 10s, so not all final pixel values were multiple of 9)
This looked too complex to decipher, so I gave up :-(

However, last month I wrote my own JPEG-LS codec, and recognised the above pattern in images compressed using the lossy ("near lossless") mode, with a maximum permitted error (NEAR) of 4 (2 x NEAR + 1 = 9). I therefore revisited the Hologic examples, and it was immediately apparent that they are actually encoded using JPEG-LS, but without any of the expected JPEG markers. It was only a small amount of work to identify the other features required for full pixel data decoding, so I include below a recipe for re-writing such images into a form in which the pixel data for all frames may be accessed by any DICOM application which supports JPEG-LS without needing to expand to fully decompressed form. I have not attempted to re-create all the non-pixel data required to make valid BTO objects - I'll leave that to others!

Basic description of the private data

a) There are 2 versions of the set of frames - they appear to me to be essentially the same images, but with one of them at approximately half the resolution of the other.

b) The data is encoded using JPEG-LS in near-lossless mode, with a maximum error of 4. Due to the way that JPEG-LS works, this value must be correct, as any attempt to use a different value produces "garbage" from the decoder.

Decoding procedure:
1. Make a new SOP instance to hold the pixel data - and copy any attributes you wish to preserve from the original (not including the private data)
2. Decide whether you wish to access the full resolution or lower resolution version of the data, and (from the original SCO), select the appropriate private data sequence - 7E01,1010 for full resolution or 7E01, 1011 for lower resolution
3. Within the chosen sequence, there will be a collection of DICOM datasets, each of which will contain element 7E01,1012 - which is of type OB - these should be concatenated in order into an array of byte values (called hereafter, "data").
4. Locate the following values in the data, and set into appropriate DICOM attributes in the new image:
data[20-21] : Frame Count => 0028,0008
data[24-25] : Columns => 0028,0011
data[28-29] : Rows => 0028,0010
data[32] : Bits Stored => 0028,0101

Set corresponding values to 0028,0100 (16) and 0028,0102 (Bits Stored - 1), as well as 0028,0004 = MONOCHROME2

5. Construct a matching JPEG-LS header, using these and other values:
0xFF, 0xD8, // Start of image (SOI) marker
0xFF, 0xF7, // Start of JPEG-LS frame (SOF55) marker – marker segment follows
0x00, 0x0B, // Length of marker segment = 11 bytes including the length field
0x08, // P = Precision [Set from data[32] ]
0x00, 0x00, // Y = Number of lines [Set from data[28-29] - reversed to make big endian]
0x00, 0x00, // X = Number of columns [Set from data[24-25] - reversed to make big endian]
0x01, // Nf = Number of components in the frame = 1
0x01, // C1 = Component ID = 1 (first and only component)
0x11, // Sub-sampling: H1 = 1, V1 = 1
0x00, // Tq1 = 0 (this field is always 0)
0xFF, 0xDA, // Start of scan (SOS) marker
0x00, 0x08, // Length of marker segment = 8 bytes including the length field
0x01, // Ns = Number of components for this scan = 1
0x01, // Ci = Component ID = 1
0x00, // Tm1 = Mapping table index = 0 (no mapping table)
0x00, // NEAR [Set from data[36] ] -
0x00, // ILV = 0 (interleave mode = non-interleaved)
0x00 // Al = 0, Ah = 0 (no point transform)

6. Locate the index to the frame positions in the encoded data. This starts 1024 bytes before the end of "data" and consists of a series of 4 byte little-endian values, giving the start of each frame relative to the start of data. It includes an extra value at the end to allow the calculation of the length of the last frame.
[注：Dave Harvey 原文描述的是 TC 格式（HLXS）的偏移表位置。对于 TV 格式（HLXP），偏移表位于 data 末尾前 (frameCount+1)×4 字节处，而非固定 1024 字节。详见下方「解析步骤 - 步骤 5」。]
7. Restruct each frame as JPEG-LS data, by extracting the encoded data from data[index[frame]] to data[index[frame+1]-1], then prepending the JPEG-LS data from step 5, and appending an EOI marker (FF, D9). If the frame length is odd, append an additional 00 byte. Each frame can now be packed as a new fragment into the new SOP instance (remembering to include a basic offset table as the first fragment).
8. Add an 0002 group meta-header, indicating that the transfer syntax is 1.2.840.10008.1.2.4.81 (JPEG-LS in near-lossless mode)
The positions of the important values in data are empirical, but the numbers of frames, width and height are well-established, as they vary between images, and are consistent. The values for precision (10) and NEAR (4), are less certain, as all images I have seen contain the same values, but their positions seem logical, so they are probably correct.

Interestingly, the images generated this way are even smaller than the Hologic originals, as they only contain one of the 2 resolution versions - the high resolution one works out at about 75% of the original size, and the lower one at 25% of the original.

The above recipe has worked for all Hologic SCO objects I have tried it on so far, and gives pixel values identical to the decopmressed versions available on the site from which they were obtained, but being entirely empirical, it is quite possible that there may be subtleties which have escaped me, so if you find any images for which it does not work (or if you need any guidance on how to use the above notes), please do get in touch.

After some questions and further examples from other people, I have a few small additions and clarifications to make to my original observations:

1. Even once decoded into standard JPEG-LS, very few "standard" systems will be able to view these images as they stand, as JPEG-LS is implemented in very few viewers and toolkits (we only added it ourselves this week!) The reason is that JPEG-LS is an utterly different compression technique to the other "JPEG" formats (each of which is similarly unrelated to the others!)
2. Whilst my original test images had 2 different resolution versions, it seems that other Hologic SCO objects might only have a single version (in the "high" resolution sequence - 7FE1,1010)
3. A raw projection image that I was sent for checking varied slightly from the above (and from other images from the same source), in that it used JPEG-LS in lossless mode (NEAR = 0). This did have 0 in data[36], validating the supposition that this location is indeed the value of NEAR. The algorithm above still worked, but ideally, when transcoding such images, the transfer syntax should be set as 1.2.840.10008.1.2.4.80 (not .81) to indicate lossless mode.
4. When using the offsets from step 7 of my recipe, it is important to note that the offsets are from the very start of the binary data, NOT from the start of the 2nd block (yes, that's where the frames actually are, but the OFFSET is measured from the beginning, so the offset of the first frame will be the same as the length of the 1st block)

Dave Harvey
解析流程图
暂时无法在飞书文档外展示此内容
解析目标
将 Hologic 私有 JPEG-LS 编码数据 → 标准 DICOM 文件（兼容所有主流 DICOM 工具）​
解析步骤
1. 数据预处理
- 新建 DICOM SOP 实例（作为解析后数据的 “载体”）
- 复制原始 SCO 的非私有属性（保留设备、患者等基础信息）
- 选择分辨率版本（二选一）：
- 高分辨率：私有数据序列 7E01,1010
- 低分辨率：私有数据序列 7E01,1011（部分文件仅含高分辨率）
2. 私有数据拼接
- 在选定的分辨率序列中，提取所有含私有数据元素 7E01,1012（OB 类型，字节流）的数据集
- 按数据集顺序拼接所有 7E01,1012 的字节流，生成统一原始字节数组（记为「data」）
3. 提取关键元数据（核心步骤）
从「data」字节数组中定位关键参数，映射到 DICOM 标准属性，位置与对应关系如下：​
data 字节位置
提取内容
对应 DICOM 标准标签
存储格式 / 补充说明
20-21 字节
帧数（Frame Count）
0028,0008
小端序（Little-Endian）
24-25 字节
列数（Columns）
0028,0011
小端序，对应图像宽度
28-29 字节
行数（Rows）
0028,0010
小端序，对应图像高度
32 字节
存储位深度（Bits Stored）
0028,0101
需同步设置关联属性：- 0028,0004（MONOCHROME2，单色模式）- 0028,0100（16，位分配）- 0028,0102（Bits Stored-1，高位）
36 字节
NEAR 值（最大误差）
-
决定编码模式：- NEAR=4 → 近无损（传输语法：1.2.840.10008.1.2.4.81）- NEAR=0 → 无损（传输语法：1.2.840.10008.1.2.4.80）
40 字节起（24 字节 / 帧）
像素间距、切片位置
0028,0030（像素间距）0020,1041（切片位置）
每帧结构：- 前 4 字节（小端 32 位浮点数）= 像素间距- 9-12 字节（小端 32 位浮点数）= 切片位置
4. 构建 JPEG-LS 标准头
- 补充 JPEG-LS 编码的 “标准标识”，让解码工具识别
- 标准头结构（动态替换步骤 3 提取的元数据）：
0xFF,0xD8,          // SOI：图像起始标记
0xFF,0xF7,          // SOF55：JPEG-LS帧起始标记
0x00,0x0B,          // 标记段长度（11字节）​
(Bits Stored),      // 精度（取自data[32]）​
(Rows反转字节序),0x00,  // 行数（转大端序）​
(Columns反转字节序),0x00,// 列数（转大端序）​
0x01,               // 组件数（1，单色图像）​
0x01,0x11,0x00,     // 组件ID、子采样、映射表索引
0xFF,0xDA,          // SOS：扫描起始标记
0x00,0x08,          // 标记段长度（8字节）​
0x01,0x01,0x00,     // 扫描组件数、组件ID、映射表索引
(NEAR值),0x00,0x00,0x00// NEAR值、交织模式、点变换
5. 定位帧偏移，重构单帧数据
- 帧偏移索引位置（TC/TV 双格式自动检测）：
  - TC 格式（HLXS）：「data」末尾前 1024 字节（固定偏移）
  - TV 格式（HLXP）：「data」末尾前 (frameCount+1)×4 字节（动态偏移，紧贴帧数据尾部）
  - 检测逻辑：优先尝试 TC 策略，验证偏移值单调递增且范围合法；失败则回退 TV 策略
- 偏移表结构：由 (frameCount+1) 个 4 字节小端序值组成，每个值对应一帧的起始偏移（额外的最后一个值用于计算末帧长度）
- 单帧重构操作：
1. 按偏移量提取单帧原始编码数据（data [偏移量 [帧号]] 至 data [偏移量 [帧号 + 1]-1]）
2. 前缀添加步骤 4 构建的 JPEG-LS 标准头
3. 后缀添加 EOI 标记（0xFF,0xD9，图像结束）
4. 对齐处理：若帧数据长度为奇数，追加 1 个 0x00 字节
6. 生成标准 DICOM 文件
- 组装像素数据：将所有重构后的单帧数据作为新 SOP 实例的 “像素数据” 片段（首个片段含基本偏移表）
- 添加元数据：补充步骤 3 提取的所有 DICOM 标准属性
- 指定传输语法：根据 NEAR 值选择对应语法（近无损 / 无损）
- 保存文件：生成标准 DICOM 文件（.dcm），可直接被 PACS、影像 Viewer 识别
Demo项目
根据hologic SCO类型的数据解码原理，实现了本解码工具，用于解码 Hologic 乳腺断层合成 DICOM 文件中的 JPEG-LS 编码像素数据，并转换为 PNG 图像，以供VCP，VNA等项目开发者参考使用。
暂时无法在飞书文档外展示此内容
12.05 update: 增加fo-dicom解码
暂时无法在飞书文档外展示此内容
12.09 update: 增加dicom导出
暂时无法在飞书文档外展示此内容
1. 项目结构
jpegls-dicom-decode-test/
├── HologicSCODicomFileParser.cs    # Hologic DICOM 解析器
├── JpegLsDecoder.cs                # JPEG-LS 解码器 DLL 包装
├── PngConverter.cs                 # PNG 转换工具
├── Program.cs                      # 主程序
├── test-hologic.ps1                # 测试脚本
├── jpegls-decoder.dll              # JPEG-LS 解码器 DLL（需复制到可执行文件层）
└── output/                         # 输出目录
2. 依赖包
- fo-dicom (5.1.3) - DICOM 文件处理
- SixLabors.ImageSharp (3.1.5) - 图像处理和 PNG 保存
3. 运行测试脚本（使用新版小工具请参考内部PrintUsage）
3.1 使用测试脚本自动完成构建和测试：
cd "d:\Cursor Workspace\jpegls-dicom-decode-test"
.\test-hologic.ps1 <your-hologic-dicom-file.dcm>
示例：
# 使用默认输出目录
.\test-hologic.ps1 sample.dcm
# 指定输出目录
.\test-hologic.ps1 sample.dcm ./my_output
3.2 如果需要手动运行，执行以下步骤：
# 1. 复制 DLL
Copy-Item "d:\vcp-utility\output\win\jpegls-decoder.dll" .

# 2. 构建项目
dotnet build --configuration Release

# 3. 复制 DLL 到输出目录
Copy-Item jpegls-decoder.dll .\bin\Release\net8.0\
Copy-Item jpegls-decoder.dll .\bin\Debug\net8.0\

# 4. 运行程序
dotnet run --configuration Release -- <dicom-file> [output-dir]
3.3 输出文件
程序会在输出目录生成以下文件：
单帧 PNG（8位归一化）
- frame_0000_normalized.png
- frame_0001_normalized.png
- ...
- 像素值自动归一化到 0-255
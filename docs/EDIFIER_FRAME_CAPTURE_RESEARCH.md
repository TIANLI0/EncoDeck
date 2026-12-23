# 漫步者耳机协议抓帧研究

社区调查：2026-12-18。Free Pro 真机复核：2026-12-20。

## 结论

已核对 mEDIFIER、devicePEQ、HyperEars、Macifier、BudsLink 的固定提交源码与记录。未找到花再 Free Pro 的精确协议或型号配置。其他型号只可借鉴**抓帧方法**，不能借用其命令值、加密开关、电量布局或 BLE 服务。

本机已实测区分两个通道：标准 SPP（COM3）的 `0xBE` 回包不能用于该型号的控制。官方 App 通过私有 RFCOMM 服务与 Free Pro 通信，使用现有 Edifier v1 帧。Windows 已验证单电量和三类设置的读写，完整依据见[协议发现第 14.1 节](PROTOCOL_FINDINGS.md)。以下社区资料只用于说明取证方法。

## GitHub 一手证据

### mEDIFIER：SPP 帧和 Logcat 标签

固定提交 [mEDIFIER `10056b5`](https://github.com/wh201906/mEDIFIER/tree/10056b51ce1b354fdf2b18e35e61f8a0b8520cd5) 的[双金标记录](https://github.com/wh201906/mEDIFIER/blob/10056b51ce1b354fdf2b18e35e61f8a0b8520cd5/doc/KnownCommands/W820NB_Double_Gold.txt#L1-L14)写明私有 SPP UUID `EDF00000-EDFE-DFED-FEDF-EDFEDFEDFEDF` 和官方 App Logcat 标签 `SPPUtil`。文件记录多组 `sendData` / `readData` 对，例如降噪 `AA02C1022188` → `BB03C1020621A0`，电量查询 `AA01D02194` → `BB02D04D21F3`。

同提交的 [Android MainActivity.java](https://github.com/wh201906/mEDIFIER/blob/10056b51ce1b354fdf2b18e35e61f8a0b8520cd5/Android/app/src/main/java/priv/wh201906/medifier/MainActivity.java#L41-L48) 定义 SPP UUID；[连接与发送](https://github.com/wh201906/mEDIFIER/blob/10056b51ce1b354fdf2b18e35e61f8a0b8520cd5/Android/app/src/main/java/priv/wh201906/medifier/MainActivity.java#L221-L279) 使用 `BluetoothSocket` 与 `OutputStream.write`。这确认该项目的测试路径是经典 RFCOMM/SPP。

可先只读观察官方 App 是否仍输出该标签：

```powershell
. E:\Code\tools\env.ps1
adb logcat -v time -s SPPUtil
```

这个标签和上述帧来自 W820NB 双金标。Free Pro 在本机的 Edifier Connect 8.4.39 上没有可用的 `SPPUtil` 收发记录。

### devicePEQ：Frida hook 官方 App 字节流

固定提交 [devicePEQ `0617f38`](https://github.com/jeromeof/devicePEQ/tree/0617f382e76629792a5933e6933e4b396a756a93) 的 [W830NB findings](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/EDIFIER_W830NB_FINDINGS.md#L1-L42) 记录：目标是 W830NB，安卓机有 root，配套 ConneX App；该机实际走经典 SPP。文档称使用 Frida 16.7.19 hook Java `OutputStream.write()` 和 `InputStream.read()`，见[工具说明](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/EDIFIER_W830NB_FINDINGS.md#L176-L182)。

同提交的 [test_edifier_simple.js](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/test_edifier_simple.js#L7-L39) 实际打印 TX 与 RX 十六进制；[样例输出](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/edifier_test_output.txt#L13-L30) 捕获 EQ 请求与回读：

```text
TX AA EC C4 00 01 A5 00
TX AA EC D5 00 00 6B
RX BB EC D5 00 01 A5 22
```

它证明如何抓到**应用实际交给蓝牙 I/O 的字节**，不证明 W830NB 的 `D5` 载荷语义可直接套给 Free Pro。报告中把单字节 `A5` 解释成 165；其他仓库会先按机型 XOR `0xA5`，因此不能照抄这个语义解释。

该仓库 [Quick Start](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/EDIFIER_QUICK_START.md#L11-L60) 提供根权限下运行 `frida-server`、查找 App 包名、前台连接耳机并采集的流程。`capture_bluetooth.py` 包装器可将输出存入文件，详见 [bluetooth_toolkit.py](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/bluetooth_toolkit.py#L6-L24) 和 [capture 命令](https://github.com/jeromeof/devicePEQ/blob/0617f382e76629792a5933e6933e4b396a756a93/bluetooth_tools/cli_tools/bluetooth_toolkit.py#L73-L100)。文档列出的示例包名是占位候选；本机已观察到的包名是 `com.edifier.edifierconnect`，运行时仍应按设备当前包名确认。

**该仓库同一提交的文档互相矛盾。** `EDIFIER_CAPTURE_GUIDE.md` 把 W830NB 写成 BLE/GATT，且示例把 `0xBB` 说成发送头；但 `EDIFIER_W830NB_FINDINGS.md`、`test_edifier_simple.js` 样例以及 mEDIFIER 的 SPP 实现指向经典 SPP、TX `0xAA`、RX `0xBB`。采集时应以原始 socket hook、帧字节和实际实现为准，不以该指南中的 BLE 描述为依据。

### HyperEars：社区协议测试 App 和机型差异

固定提交 [HyperEars `361d279`](https://github.com/silverpoetry/HyperEars/tree/361d27970002ea86a778a7eaf722c3c022975591) 的 [Edifier 协议记录](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/docs/edifier-bes-protocol.md#L3-L20)标出证据型号：W860NB PRO 来自 Edifier Connect 8.4.39 真机流量，花再 Evo Pro 来自 PR #17，FitBuds Turbo 来自贡献者真机。文档没有说明 W860NB PRO 原始流量 hook 的具体工具；不要把它写成明确的 HCI 抓包方法。

文档提供完整 SPP 帧和逐字节解析。常见 BES v2 格式为 `[AA/BB][EC][cmd][len BE16][payload][sum8]`；多数机型 payload 双向 XOR `0xA5`，FitBuds Turbo 是明文。Evo Pro 使用 `0xF2` 状态查询、噪声槽位 `0x1B`；这和 Free Pro 的已知 `0xBE` 回包不同。见 [Evo Pro 帧](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/docs/edifier-bes-protocol.md#L114-L150) 和 [Turbo 帧](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/docs/edifier-bes-protocol.md#L152-L168)。

仓库还包含 [RfcommProbeClient.kt](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/protocol-test/src/main/java/dev/hyperears/protocoltest/RfcommProbeClient.kt#L270-L340)：以私有 SPP UUID 连接、可回退 RFCOMM channel 1，并直接暴露读写原始 bytes。其 protocol-test UI/日志用序号标记 TX/RX，并有原始命令输入入口（[ProtocolTestViewModel.kt](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/protocol-test/src/main/java/dev/hyperears/protocoltest/ProtocolTestViewModel.kt#L571-L620)）。这是可复现的独立 SPP 探针设计；但其默认 Edifier 识别只检查 `edifier`、W860NB、W820NB、W830NB（[识别逻辑](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/protocol-test/src/main/java/dev/hyperears/protocoltest/RfcommProbeClient.kt#L221-L250)），Free Pro 需手动选择 BES 探测目标。探针的默认解析器只接受 `0xBB/0xCC`；要调查 `0xBE`，首先保存和查看原始 incoming bytes，不能只看解析后的 UI。

HyperEars 资料说明 TWS `0xF2` 第 0 字节是元数据，不是百分比；耳机组件 `0` 表示不可用，而单电量 `0xD0` 的有效 `0%` 在已证实方言中可保留。见[电量边界](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/docs/edifier-bes-protocol.md#L133-L143)与[解析规则](https://github.com/silverpoetry/HyperEars/blob/361d27970002ea86a778a7eaf722c3c022975591/protocol/src/main/java/dev/hyperears/protocol/edifier/EdifierWireCodec.kt#L110-L159)。因此 `0x00` 的含义必须由 Free Pro 的有效帧结构和 UI 对照确认。

### Macifier 与 BudsLink：BLE 参考不能混作 SPP

[Macifier 固定提交 `5479859`](https://github.com/luanyufei/Macifier/tree/547985930840a1c374659351fc8ca1e47a53e97d) README 声称 W820NB 经典版真机通过，但其他型号标为理论适配（[设备证据](https://github.com/luanyufei/Macifier/blob/547985930840a1c374659351fc8ca1e47a53e97d/README.md#L49-L59)）。其实现是 BLE GATT：启用 Notify 后发送一次 `0xD8` 握手，并订阅 Notify 数据回调，见 [MacifierDeviceManager.swift](https://github.com/luanyufei/Macifier/blob/547985930840a1c374659351fc8ca1e47a53e97d/Macifier/Services/MacifierDeviceManager.swift#L492-L610)。这是另一条传输路径；本项目记录中 Free Pro 的 Windows 服务扫描未见 GATT 服务，不能直接采用。

[BudsLink X5 Pro](https://github.com/maniacx/BudsLink/blob/ba3160dfce72c192ebbdf2697b0341aa1e78fb56/src/lib/devices/edifierBuds/deviceConfigs/X5Pro.js#L3-L40) 也是 BLE 变体：控制 GATT 服务因硬件修订而不同，通知/写入特征是 `48090001/48090002`，见 [edifierBudsDevice.js](https://github.com/maniacx/BudsLink/blob/ba3160dfce72c192ebbdf2697b0341aa1e78fb56/src/lib/devices/edifierBuds/edifierBudsDevice.js#L19-L79)。它的 X5 Pro 电量、槽位 `0x17` 和加密配置均为特定机型信息，不能外推 Free Pro。

## Free Pro 实际取证

1. Android 16 厂商 HCI 缓存未覆盖对应操作，`SPPUtil` 也未提供原始帧。本轮未重开 HCI、切换蓝牙或重复 COM3 查询。
2. 打开设备主页，系统蓝牙记录显示与目标耳机对应的私有 RFCOMM 连接。对照官方 App 中该设备、该服务的 `BluetoothSocket` 读写，确认实际通道。使用用户已安装的 MagiskFrida 17.32.1-1 和临时 Windows 客户端 17.32.1。
3. 第一轮记录官方 App 内可恢复的设置变化；第二轮记录 App 重连首帧、单电量 85%、降噪、音效和游戏模式。119 条读写记录按方向重组为 116 个完整 v1 帧，全部校验通过。原始数据只存于本地被 Git 忽略的 `artifacts/verification/freepro/raw/`，不公开地址、名称响应和握手载荷。
4. 补采环境声独立查询时，Java 桥初始化报 `access violation accessing 0x0`，该次无有效帧。客户端已断开，未继续附加。通过普通 App 确认恢复降噪、经典、游戏关；系统 activity / power / bluetooth_manager / audio 均存在。已清理临时 Windows 客户端和采集程序，未改变用户安装的手机模块。

## Windows 复核

用户将耳机连接 Windows 后，EncoDeck 的私有 RFCOMM 会话读到 82%。环境声的独立 `CC` 回读为 `03 06`，降噪为 `02 06`，补齐了 Android 侧缺失的证据。音效四个值和游戏开关均经写后查询、恢复和再次查询验证。测试使用实测脱敏短帧；单元测试中的握手载荷替换为等长模拟数据。

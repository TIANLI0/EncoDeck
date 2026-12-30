# 设备兼容性（COMPATIBILITY）

以下为当前开发版的设备与功能列表；正式版以对应版本为准。同一行设备具有相同的功能范围。实际可用项仍取决于固件和设备返回的能力；目前主要在 OPPO Enco X4 上完成真机验证。除特别注明外，其他品牌的验证均为字节向量和模拟设备测试，不代表真机验证。

## EarFun / ATVEL

新增 23 条 GAIA / EF 型号记录，包含 **EarFun Air Pro 4+ (TW700)**、Air Pro 4、4+AI、5、3、4i、Free Pro 3、Free 2S、Air S、Air 2 NC、Air Life、OpenJump、Clip、Clip 2、Wave Pro X、Wave Life、Tune Pro、Wave Pro 2 及硬件变体、ATVEL Tune S5 ProX。电量和固件只读；控制功能按型号直接提供，无需开启实验性功能，每次写入都读回确认。仍在收集真机反馈。协议事实取自 [EarKit](https://github.com/ChuiFeng-wind/EarKit/tree/a77acd18890a5f28746c2303bfff0e23fff8d8ca)（MIT），经 Windows 已配对设备的 SPP RFCOMM 控制。按型号提供降噪／通透及子模式、游戏模式、双设备开关、入耳检测、固定空间音频、25% 步进的提示音量、自动关机、查找、触控手势、按耳禁用触控、通话麦克风（高通方案型号）、耳机端 LDAC／aptX Adaptive／aptX Lossless 开关，以及已配对设备列表（查看、连接、断开）、自定义 EQ 曲线与预设、恢复出厂。LDAC 与双设备连接互斥，开启任一项会先关闭另一项；Air Pro 4、4+、5、4i、Wave Pro X、Clip 2 开启双设备连接（Clip 任意切换）时耳机会重启，EncoDeck 随后自动重连。设备列表只含部分地址和截短的名称，耳机不支持从列表删除设备。EarFun 只经传统蓝牙控制，EncoDeck 不维持它的 LE 链路；只有 Windows 为它提供了 LE Audio 输出时才显示 LE Audio。EQ 只写不读：十段型号（GAIA 及 EF）按 ±6 dB、0.5 dB 一档写入，六段型号（Air S、Free 2S、ATVEL Tune S5 ProX）按 ±10 dB 整数 dB 写入，预设只是套用到这条曲线的起点；耳机不回报当前曲线，EncoDeck 显示并保存自己上次发送的曲线，在其他 App 里修改后不会同步。恢复出厂须在设备页二次确认，耳机会清除所有配对，需在 Windows 里删除后重新配对。设置回报的解析与 EarKit 一致：Air Pro 4+ 入耳检测只看低四位，自动关机回报 0 视为“从不”，手势回报按固定位置读取、忽略多余字节；启动时没有应答的设置会在之后三次刷新中再询问。不提供 OTA 和专用 BLE／COM 回退。13 条精确官网照片由 EncoAPI 提供，缺图不借用其他型号；未取得经核查的官方开盖动画。

## OPPO / 一加 / realme / DIZO


| 兼容设备 | 对应功能 |
| --- | --- |
| OPPO Enco X4、OPPO Enco Bohr、OnePlus Buds Pro 4、OnePlus Buds Bohr | 电量、充电状态、降噪、通透、自适应降噪、降噪档位、预设 EQ、自定义 EQ、空间音频、头部跟踪、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、提示音量、动态低音、固件信息 |
| OPPO Enco M31、OPPO Enco W31、realme Buds Wireless 2S、realme Buds Wireless 3、realme Buds Wireless 3 Neo、realme Buds Wireless 5 ANC、realme Buds Wireless 6 ANC、realme Buds Air 3、realme Buds Q2s、realme Buds T100、realme Buds Air 3 Neo、realme Buds T110、realme Buds T01、realme Buds T200 Lite、realme Buds T200x、realme Buds Air 2 Neo、realme Buds Air、realme Cobble Speaker、realme Buds Q2、realme Buds Air Pro、realme Brick Speaker、realme Buds Air 2、realme Buds Wireless 2、realme Buds Wireless 2 Neo、DIZO Wireless、DIZO GoPods D、DIZO GoPods、realme Pocket Speaker、realme Buds Wireless Pro、realme Buds Air Neo | 电量、充电状态、固件信息 |
| OPPO Enco M33 | 电量、充电状态、降噪、通透、预设 EQ、手势设置、查找耳机、贴合度检测、动态低音、固件信息 |
| OnePlus BulletsWireless Z2 ANC | 电量、充电状态、降噪、通透、预设 EQ、自定义 EQ、手势设置、查找耳机、贴合度检测、动态低音、固件信息 |
| OnePlus Bullets Wireless Z3 | 电量、充电状态、预设 EQ、空间音频、手势设置、动态低音、固件信息 |
| OPPO Enco Free、OnePlus Buds、OnePlus Buds Z、OPPO Enco Air、OPPO Enco Play | 电量、充电状态、手势设置、查找耳机、固件信息 |
| OPPO Enco W51 | 电量、充电状态、佩戴检测开关、手势设置、查找耳机、固件信息 |
| OnePlus Buds Pro | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、固件信息 |
| OnePlus Buds Z2 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、佩戴检测开关、手势设置、查找耳机、贴合度检测、固件信息 |
| OPPO Enco X | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、佩戴检测开关、手势设置、查找耳机、贴合度检测、固件信息 |
| OnePlus Buds N、OnePlus Nord Buds 2r、OnePlus Buds V | 电量、充电状态、预设 EQ、自定义 EQ、游戏模式、手势设置、查找耳机、固件信息 |
| OnePlus Nord Buds CE、OPPO Enco R、OPPO Enco Air2、OPPO Enco Air2i、OPPO Enco Buds2、OPPO Enco Air 3i | 电量、充电状态、预设 EQ、游戏模式、手势设置、固件信息 |
| OPPO Enco Free2、OPPO Enco Free2i | 电量、充电状态、降噪、通透、预设 EQ、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、固件信息 |
| OnePlus Buds Pro 2、OnePlus Buds Pro 2（轻享版）、OnePlus Buds Pro 2R | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、动态低音、固件信息 |
| OPPO Enco Buds、OPPO Enco Air Lite | 电量、充电状态、游戏模式、手势设置、固件信息 |
| OnePlus Nord Buds 2、OnePlus Buds Ace | 电量、充电状态、降噪、通透、预设 EQ、自定义 EQ、游戏模式、手势设置、查找耳机、动态低音、固件信息 |
| OPPO Enco Air2 Pro、OPPO Enco R Pro | 电量、充电状态、降噪、通透、预设 EQ、游戏模式、佩戴检测开关、手势设置、查找耳机、固件信息 |
| OPPO Enco X2 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、固件信息 |
| OnePlus Buds 3、OnePlus Nord Buds 3 Pro | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、动态低音、固件信息 |
| OnePlus Buds Pro 3 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、空间音频、头部跟踪、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、动态低音、固件信息 |
| OPPO Enco Air3、OPPO Enco R2、OPPO Enco Air3s | 电量、充电状态、预设 EQ、空间音频、游戏模式、手势设置、双设备连接、查找耳机、固件信息 |
| OnePlus Buds Ace 2、OnePlus Nord Buds 3 | 电量、充电状态、降噪、通透、预设 EQ、自定义 EQ、空间音频、游戏模式、手势设置、双设备连接、查找耳机、动态低音、固件信息 |
| OnePlus Buds 4 | 电量、充电状态、降噪、通透、自适应降噪、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、提示音量、动态低音、固件信息 |
| OnePlus Nord Buds 3r、OnePlus Buds 3V、OnePlus Nord Curie DO、OPPO Enco Air4i、OPPO Enco Buds3 Pro、OPPO Enco R4、OPPO Enco Buds3s | 电量、充电状态、预设 EQ、自定义 EQ、空间音频、游戏模式、手势设置、双设备连接、查找耳机、提示音量、固件信息 |
| OPPO Enco Air3 Pro、OPPO Enco Free3、OPPO Enco Air4 Pro、OPPO Enco R3 Pro | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、固件信息 |
| OnePlus Open Buds、OPPO Enco Clip、OPPO Enco Clip2、OPPO Enco Nobel、OnePlus Buds Clip、OnePlus Open Nobel | 电量、充电状态、预设 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、提示音量、固件信息 |
| OnePlus Buds Ace 3、OnePlus Nord Buds Einstein 1、OnePlus Nord Buds 4 Pro、OnePlus Nord Buds Einstein 2、OnePlus Nord Buds 4、OnePlus Nord Buds ohm EX、OPPO Enco Air5 Pro、OPPO Enco Einstein 1、OPPO Enco Einstein 3 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、提示音量、动态低音、固件信息 |
| OPPO Enco X3i | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、动态低音、固件信息 |
| OPPO Enco Air2（新声版）、OPPO Enco Air3i、OPPO Enco R3 | 电量、充电状态、预设 EQ、空间音频、游戏模式、手势设置、固件信息 |
| OPPO Enco X3 | 电量、充电状态、降噪、标准通透 / 人声增强、降噪档位、预设 EQ、自定义 EQ、空间音频、头部跟踪、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、固件信息；实验性 LE 配对入口，尚未真机验证 |
| OnePlus Flow Buds、OnePlus Nord Buds Laplace 4、OPPO Enco Air5s、OPPO Enco Laplace 1、OPPO Enco Laplace 2、OPPO Enco Air5s（星光版）、OPPO Enco Laplace 3 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、提示音量、动态低音、固件信息 |
| OPPO Enco Buds2 Pro | 电量、充电状态、预设 EQ、游戏模式、手势设置、查找耳机、固件信息 |
| OPPO Enco Free4、OPPO Enco X3s、OPPO Enco Free4（丹拿版） | 电量、充电状态、降噪、通透、自适应降噪、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、提示音量、固件信息 |
| OPPO Enco Air4、OPPO Enco Buds3 Pro+、OPPO Enco Air4s | 电量、充电状态、降噪、通透、预设 EQ、空间音频、游戏模式、手势设置、双设备连接、查找耳机、固件信息 |
| OPPO Enco Buds3、OPPO Enco Air4（新声版）、OPPO Enco R5、OPPO Enco xiapu OF | 电量、充电状态、预设 EQ、空间音频、游戏模式、手势设置、双设备连接、查找耳机、提示音量、固件信息 |
| OPPO Enco Air5、OPPO Enco ohm DO、OPPO Enco ohm EX、OPPO Enco ohm | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、自定义 EQ、空间音频、游戏模式、佩戴检测开关、手势设置、双设备连接、查找耳机、贴合度检测、提示音量、固件信息 |
| realme Buds Wireless 6 Neo、realme Buds Wireless 6、realme Buds Air 3S、realme Buds N1 Pro、realme Buds N1、realme TechLife Buds、realme Buds T500 | 电量、充电状态、查找耳机、固件信息 |
| realme Buds T300、realme Buds T200 | 电量、充电状态、降噪、通透、预设 EQ、查找耳机、固件信息 |
| realme Buds T310 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、查找耳机、固件信息 |
| realme Buds Clip | 电量、充电状态、预设 EQ、查找耳机、固件信息 |
| OnePlus Buds N | 电量、充电状态、预设 EQ、自定义 EQ、手势设置、查找耳机、固件信息 |
| realme Buds Air6 Pro、realme Buds Air6、realme Buds Air7、realme Buds Air7 Pro、realme Buds T500 Pro、realme Buds Air8 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、佩戴检测开关、查找耳机、固件信息 |
| realme Buds Air 5 Pro、realme Buds Air8 Pro | 电量、充电状态、降噪、通透、降噪档位、佩戴检测开关、查找耳机、固件信息 |
| realme Buds Air 5、realme Buds T500 Pro Harry Potter Edition | 电量、充电状态、佩戴检测开关、查找耳机、固件信息 |

realme 耳机的降噪与预设 EQ 按 [QuickBuds](https://github.com/spizganed/QuickBuds) 和 Gadgetbridge 记录的协议实现，上表只列出有用户在真机上确认过的型号。其他 realme 型号（如 Buds Wireless 3、T200x、T500 Pro Harry Potter Edition、TechLife Buds T500 Pro）的降噪和 EQ 暂列为实验功能，等待用户反馈。写入前会检查耳机上报的能力，写入后读回确认。

realme Buds Air6（含名称 Buds Air 6）在经典蓝牙下与 Air 5 共用握手重连优化，待 [#36](https://github.com/TIANLI0/EncoDeck/issues/36) 真机复测。

### Enco X4 验证状态

X4（固件 116/116/100）是唯一完成真机验证的 OPPO 型号。“读取 ✅”表示会话启动时从真机读到并正确解析；“写入：协议实现”表示写入路径有单元测试，但会改变听感，尚未在真机上逐项发送。

| 功能 | X4 真机验证 |
| --- | --- |
| 帧编解码、分片重组、会话、能力位图、SDP 服务发现、RFCOMM 连接 | ✅ |
| 电量（左 / 右 / 盒、充电、主动上报）、充电盒“上次读取”缓存、佩戴 / 出入盒 | ✅ |
| 降噪：关闭 / 降噪 / 通透及档位、自适应·标准 | ✅（写入回读）；自适应更少 / 更多噪音：写入：协议实现 |
| 固件版本、产品 ID / 颜色 ID、确认式命令与回滚、应答耳机请求 | ✅ |
| 预设 EQ、自定义 EQ、游戏模式、双设备连接、手势与通话手势、长捏降噪循环、点头 / 摇头接听、空间音频、BassWave、提示音量、佩戴检测、入睡暂停、Swift Pair、快捷语音指令 | 读取 ✅；写入：协议实现 |
| 查找耳机、贴合度检测 | 写入：协议实现 |
| 连接监督与重连 | 连接 / 断开 ✅；睡眠唤醒与长期稳定性待测 |

### Enco Free4 标准版 / 丹拿版

按型号配置核对，测试使用模拟设备，尚未真机验证。

| 项目 | 说明 |
| --- | --- |
| 型号识别 | 标准版 `068C10`；丹拿版 `06C010`，先按蓝牙名称识别，再以设备上报的产品 ID 确认 |
| 降噪 | 深度 / 中度 / 轻度 / 智能；自适应为独立模式，无自适应偏好档位 |
| 长按循环 | 双耳共用，可在降噪、自适应、通透、关闭中选择，至少选择一种 |
| 预设 EQ | 基础 3 种，另一种从固件 118 起提供；丹拿版另有专属预设（其中一种从固件 136 起提供） |
| 自定义 EQ | 62 / 250 / 1k / 4k / 8k / 16k Hz，增益 −6～+6 dB，最多 3 组 |
| 空间音频 | 关闭 / 固定，无头部跟踪；开启空间音频会先关闭 Hi-Res |
| 智能音量调节 | 位于“音效”页的“聆听”，耳机返回状态后才可操作，写入后回读确认 |

真机仍需核对：连接初始化、实际能力位图、全部降噪档位、智能音量调节、手势、自定义 EQ 和双设备连接。

### 双设备管理

双设备连接开关、设备列表和远程管理是三项独立能力。固件不支持远程管理时，EncoDeck 只保留开关和设备列表，并提示到对应设备的蓝牙设置中连接、断开或移除；支持时，每次操作都回读设备列表确认目标设备状态。

## vivo / iQOO

| 兼容设备 | 对应功能 |
| --- | --- |
| vivo TWS 1 | 电量、充电状态、佩戴状态（只读）、固件信息 |
| vivo TWS Neo、vivo TWS 2e、vivo TWS Air、vivo TWS A1、iQOO TWS Air、vivo TWS Air2、vivo TWS A2、iQOO TWS Air2、vivo TWS 3i、iQOO TWS 1i、vivo TWS A3、vivo TWS 3i (Long Battery) | 电量、充电状态、预设 EQ、佩戴状态（只读）、查找耳机、固件信息 |
| vivo TWS 2、vivo TWS 3、vivo TWS 3 Pro、vivo TWS Air Pro、vivo TWS A1 Pro、iQOO TWS Air Pro、vivo TWS X1、iQOO TWS 1、vivo TWS 3e、iQOO TWS 1e | 电量、充电状态、降噪、通透、预设 EQ、佩戴状态（只读）、查找耳机、固件信息 |
| vivo TWS 4、iQOO TWS 2、vivo TWS 4 Hi-Fi、vivo TWS Air3 Pro、iQOO TWS Air3 Pro、vivo TWS Air3 Pro (Long Battery)、vivo TWS 5、vivo TWS 5 Hi-Fi、iQOO TWS 5、iQOO TWS 5e、vivo TWS 5e、vivo TWS 5 Pro | 电量、充电状态、降噪、通透、预设 EQ、游戏模式、佩戴状态（只读）、查找耳机、固件信息 |
| vivo TWS Air3、iQOO TWS Air3、vivo TWS A4、vivo TWS 5i、vivo TWS A5、iQOO TWS 5i | 电量、充电状态、预设 EQ、游戏模式、佩戴状态（只读）、查找耳机、固件信息 |
| vivo Headphones、iQOO Headphones | 电量、充电状态、降噪、通透、预设 EQ、游戏模式、查找耳机、固件信息 |

以下设置均在耳机回报当前值后才显示，写入后以耳机回报的新值确认；未知取值只显示，不会被改写：

| 功能 | 适用型号 | 证据 |
| --- | --- | --- |
| 双击（左右耳分别设置）、长按功能、长按切换的降噪模式；佩戴检测开关 | vivo TWS 3e | 社区真机抓包重放（TWS-Pods-PC，固件 2.5.9） |
| 同上 | 其他 vivo / iQOO 真无线型号 | 按协议实现，未真机验证；需开启实验功能 |
| 双设备列表：显示已配对设备，连接、断开其他设备，移除未连接的设备 | vivo TWS 5 | 社区真机验证（vivopods-mac，固件 2.11.1） |
| 同上 | vivo TWS 5 Hi-Fi、vivo TWS 5 Pro、iQOO TWS 5、vivo TWS 5e、iQOO TWS 5e、vivo TWS 5i、vivo TWS A5、iQOO TWS 5i、vivo / iQOO Headphones | 按协议实现，未真机验证；需开启实验功能 |

- vivo TWS 3e 始终可连两台设备，但不回报设备列表，因此不显示双设备卡片。双设备总开关无法回读当前状态，暂不提供。
- 本机（这台电脑）不能从列表中断开，请在 Windows 蓝牙设置中断开；正在连接的设备需先断开才能移除。
- 控制通道优先使用经典蓝牙 RFCOMM；耳机没有该服务时改用 BLE GATT（消息不带 `FF` 帧头）。GATT 方式按社区 TWS 5 抓包实现，未在 Windows 真机验证。

## 华为

依据社区项目 [OpenFreebuds](https://github.com/melianmiko/OpenFreebuds/tree/0b4f14c0b500d491f0fb4ea38f2984ec334e3649)（含 [vicrodh 分支](https://github.com/vicrodh/OpenFreebuds/tree/a12ccc5a4030cba6ce2b8e9a402209b2e63268f5)）、[HuaweiPods](https://github.com/Nshpiter/HuaweiPods/tree/115f080100c07fb51174b3238473c512a2c6d3b8) 与 [EZBuds](https://github.com/CenSher/EZBuds/tree/4d1c6aaddb3b089cfb1b464ac86b65e3fa365ce2) 的协议实现和实机记录移植，并参考 Gadgetbridge、fxxkHilife 的公开测试结果。**EncoDeck 本身尚未在华为真机上验证**；“社区真机依据”列出参考项目在真机上测试或抓包并读回确认的项目，其余按协议实现，只有字节向量和模拟设备测试。

| 兼容设备 | 对应功能 | 社区真机依据 |
| --- | --- | --- |
| HUAWEI FreeBuds 3 | 电量、充电状态；降噪无法回读，暂不开放 | 电量（OpenFreebuds） |
| HUAWEI FreeBuds 3i | 电量、充电状态、降噪、通透 | — |
| HUAWEI FreeBuds 4E | 电量、充电状态、降噪、降噪档位、预设 EQ、佩戴检测开关 | 降噪档位、预设 EQ（HuaweiPods） |
| HUAWEI FreeBuds 4i | 电量、充电状态、降噪、通透、佩戴检测开关 | 电量、降噪、佩戴检测（OpenFreebuds） |
| HUAWEI FreeBuds 5 | 电量、充电状态、降噪、降噪档位、预设 EQ、游戏模式、佩戴检测开关 | 降噪档位、预设 EQ（HuaweiPods） |
| HUAWEI FreeBuds 5i | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、游戏模式、佩戴检测开关、双设备连接及设备列表 | 全部列出项（OpenFreebuds，含 5i 连接握手） |
| HUAWEI FreeBuds 6 | 电量、充电状态、降噪、降噪档位、预设 EQ、游戏模式、佩戴检测开关、智能音量调节（耳机返回状态后） | 全部列出项（HuaweiPods） |
| HUAWEI FreeBuds 6i | 电量、充电状态、降噪、通透（标准 / 人声增强）、降噪档位、预设 EQ、游戏模式、佩戴检测开关、双设备连接及设备列表 | 全部列出项（OpenFreebuds、HuaweiPods、fxxkHilife） |
| HUAWEI FreeBuds 7 | 电量、充电状态、降噪、通透、降噪档位、7 种预设音效、游戏模式、佩戴检测开关、智能音量调节与点头 / 摇头控制（耳机返回状态后） | 全部列出项（HuaweiPods 逐项写入并回读） |
| HUAWEI FreeBuds 7i | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、游戏模式、佩戴检测开关、左右耳佩戴状态、双设备连接及设备列表、点头 / 摇头控制（耳机返回状态后） | 全部列出项（OpenFreebuds vicrodh 分支、HuaweiPods） |
| HUAWEI FreeBuds Pro | 电量、充电状态、降噪、通透、降噪档位、佩戴检测开关、双设备连接及设备列表 | — |
| HUAWEI FreeBuds Pro 2 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、佩戴检测开关、双设备连接及设备列表 | — |
| HUAWEI FreeBuds Pro 3 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、游戏模式、佩戴检测开关、双设备连接及设备列表 | 降噪档位（HuaweiPods） |
| HUAWEI FreeBuds Pro 4 | 电量、充电状态、降噪、通透、预设 EQ、游戏模式、佩戴检测开关、左右耳佩戴状态、双设备连接及设备列表 | 全部列出项（OpenFreebuds，Windows 11）；降噪档位名称未核实，暂不提供档位 |
| HUAWEI FreeBuds Pro 5 | 电量、充电状态、降噪、通透（标准 / 人声增强）、降噪档位、7 种预设音效、游戏模式、佩戴检测开关、双设备连接及设备列表、智能音量调节与点头 / 摇头控制（耳机返回状态后） | 全部列出项（OpenFreebuds、HuaweiPods） |
| HUAWEI FreeBuds SE、HUAWEI Eyewear、HUAWEI Eyewear 3 | 电量、充电状态 | FreeBuds SE（OpenFreebuds）；Eyewear、Eyewear 3（HuaweiPods） |
| HUAWEI FreeClip | 电量、充电状态、预设 EQ、游戏模式、佩戴检测开关、双设备连接及设备列表 | 全部列出项（OpenFreebuds） |
| HUAWEI FreeBuds SE 2 | 电量、充电状态、预设 EQ、游戏模式 | 全部列出项（OpenFreebuds） |
| HUAWEI FreeBuds SE 4 | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、游戏模式 | 降噪、预设 EQ（HuaweiPods） |
| HUAWEI FreeBuds Studio | 电量、充电状态、降噪、通透、降噪档位、预设 EQ、佩戴检测开关 | — |
| HUAWEI FreeClip 2（含典藏版） | 电量、充电状态、预设 EQ、游戏模式、佩戴检测开关、双设备连接及设备列表、智能音量调节与点头 / 摇头控制（耳机返回状态后） | 电量、双设备列表（EZBuds，Windows）；其余列出项（OpenFreebuds、HuaweiPods、Gadgetbridge） |
| HUAWEI FreeArc | 电量、充电状态、预设 EQ | 预设 EQ（HuaweiPods） |
| HUAWEI FreeLace Pro | 电量、充电状态、降噪、通透、降噪档位 | 电量、降噪（OpenFreebuds） |
| HUAWEI FreeLace Pro 2 | 电量、充电状态、降噪、通透（标准 / 人声增强）、降噪档位、游戏模式、双设备连接及设备列表 | 全部列出项（OpenFreebuds） |
| HUAWEI Eyewear 2 | 电量、充电状态、游戏模式 | 电量、游戏模式（HuaweiPods） |

连接时只读查询独立空间音频（关闭 / 固定 / 头部跟踪），耳机返回有效状态后在主页和音效页开放，每次切换都以回读确认。FreeClip 2（含典藏版）、FreeBuds 7 / 7i / Pro 5 有社区写入回读记录（HuaweiPods、OpenFreebuds vicrodh 分支）；其他型号以耳机回报为准。某个模式写入后回读不一致或耳机返回错误时，本次连接内隐藏该模式（“关闭”始终保留），重新连接后再试。

**FreeBuds Pro 3** 未报告独立模式时，可在「音效 → 空间音频」查看并切换当前耳机的 Windows Sonic。需有可识别的立体声输出。系统拒绝切换或正在使用其他格式时，请打开 Windows 声音设置。头部跟踪需要[兼容的华为手机或平板](https://consumer.huawei.com/cn/support/content/zh-cn15902980/)。

- 写入一律以回读确认：耳机对写入的应答（结果码 100000）只表示已收到，不作为设置成功；其他结果码视为拒绝。部分固件（如 Pro 5 的降噪）写入后不应答，EncoDeck 不等待应答，并在首次回读仍为旧值时重读两次。
- 预设 EQ 只显示耳机自己列出的预设；耳机正在使用自定义 EQ 或未知预设时显示原始编号，不套用名称。自定义 EQ 编辑、手势、单耳降噪、防风噪、高清音质未适配。
- 双设备设备列表为只读，连接、断开、移除和优先设备请在对应设备的蓝牙设置中操作。
- 降噪模式按钮会保持耳机当前的降噪档位；FreeBuds 5i 连接后发出的数据能力请求会被应答，避免连接被耳机主动断开。
- Windows 上的已知差异（社区记录）：在 Windows 11 上开启“音质优先 / 高清音质”会导致音频断开，因此未提供此开关；佩戴检测只切换耳机自身设置，EncoDeck 不负责暂停播放。
- 社区记录中的冲突：FreeBuds Pro 3 / 7i 的降噪档位编号采用 HuaweiPods 的实机记录（与 OpenFreebuds 的通用标注不同）；Pro 5 的预设音效按 HuaweiPods 的实机记录命名。

## 水月雨 MOONDROP

依据 [MiuixMoondrop](https://github.com/huime180/MiuixMoondrop/tree/2f78f6740b2f30d1c28d75ba05badb98b2eeb687) 移植，并参考 [moondrop-control](https://github.com/FEAKEuser/moondrop-control/tree/1ec9c77a2387c698d77fb2bf25d2c62ec7ae3d5e) 的 EDGE RFCOMM 与 PEQ 记录、[FxxkMoondrop](https://github.com/bqj6666/FxxkMoondrop/tree/5f4342ebcd3cbd45975a1b593967b80493972887) 的型号表与 PEQ 读写流程、[moondrop-pc](https://github.com/herikk04/moondrop-pc/tree/4198d9a719d563fa65f6205ef6e7e94b1a67ae4e) 的太空漫游2 Windows 记录和 [Edge2Pods](https://github.com/Konakonai/Edge2Pods/tree/ab3f799d2d899d78efdd922bc7201e2fef4994ea) 的 EDGE 2 记录。**EDGE 固件 1.3.0 已在 Windows 真机验证连接与状态读取**；下表中的“社区真机”指参考项目作者在自己设备上的验证，不代表本项目 Windows 真机验证。

| 型号 | 当前范围 |
| --- | --- |
| PUDDING / 布丁 / MD-TWS-056 | RFCOMM GAIA；左右耳 / 盒电量（无数据的组件保持未知），关闭 / 降噪 / 通透 / 抗风噪 / 自适应，提示音量 0–100、提示音开关、增益、LED、双耳 TOUCHV2 手势，LHDC 与双设备连接开关；均需实际能力与状态回包 |
| EDGE / 羽翼 | Windows 优先使用经典蓝牙 RFCOMM 通道 1，BLE 作为原有路径保留；固件 1.3.0 真机已验证控制握手、固件版本、单设备电量、降噪、增益、双设备状态读取；设置写入由回读确认，其他功能仍按能力与实验性策略开放。5 个出厂 EQ 预设与五段用户 PEQ（社区真机：固件 1.4.0 写入并逐字节回读一致；本项目按协议实现，未在真机发送） |
| GOLDEN AGES 2 / 梦回2 | BLE GAIA；电量，关闭 / 降噪 / 通透 / 抗风噪，独立的读写模式映射；增益仅在固件实际提供 feature 15 且读回状态时开放，不保证 GA2 固件具备；TOUCHV2 等非确认功能须实验性开关 |
| SPACE TRAVEL 2 / 太空漫游2 | 识别及 GAIA 兼容路径；仅当固件实际提供 GAIA 服务与能力回包时可读电量和控制降噪 / 抗风噪、增益；只有 9ECA 服务的固件不可控制。EQ 预设与五段用户 PEQ（社区真机：Windows 10 读写；本项目按协议实现） |
| EDGE 2 | 经典蓝牙 RFCOMM 通道 1（社区真机：固件 1.2.5）；关闭 / 降噪 / 通透 / 抗风噪 / 自适应（ANC V2 设备值 0 / 1 / 2 / 3 / 4），整机电量、提示音、LHDC 与双设备开关。固件会原样保存任何 0–5 的值，回读一致不能证明模式真实生效，因此降噪写入仍须实验性开关 |
| NEKOCAKE / 猫饼 | 经典蓝牙 RFCOMM 通道 1（社区真机：固件 1.0.0 只回应 GAIA 子集）；无 GAIA 电量和降噪通道（降噪由耳机柄长按切换）；EQ 预设须实验性开关，其用户配置不是 PEQ 布局，不提供编辑 |
| U.C.T.S（MD-OWS-014，开放式） | 社区真机确认识别与左右耳电量；硬件无降噪，不提供降噪控制 |
| ROBIN / 知更鸟 | BLE GAIA 探测；降噪按公开的 EDGE 同款读写映射（写 1 / 2 / 4、读 0 / 1 / 2），社区日志只出现降噪 / 通透两种状态，写入须实验性开关 |
| GOLDEN AGES、MOCA、MUSIC PILL、ULTRASONIC、ALICE、SPARKS、VOYAGER、BLOCK、SPACE TRAVEL、SPACE TRAVEL 2 ULTRA | 识别和探测；型号表主要来自芯片级推断，发现的推断功能须显式开启实验性功能，不代表整机支持 |
| 名称含 MOONDROP / 水月雨但未匹配型号 | 默认通用 GAIA 只读探测，不默认开放推断的降噪写入 |

- 特有选项不作为全局功能显示：抗风噪仅在当前型号提供该档位、控制通道就绪且已选中降噪时出现；切换型号、失去连接或设备能力排除 ANC 后隐藏。
- 能力分页探测用于排除固件未提供的功能；广告中的 feature ID 不会把未知型号的模式映射自动标成已验证。
- LHDC 和双设备连接互斥，开启一项会先关闭并回读确认另一项。LHDC 这里只是耳机端开关，不等于给 Windows 安装编码器。
- 提示音开关和音量均保留完整三字节 `[enabled,volume,index]` 的其他字段；全部设置经回读确认，不把发送成功当成设备已生效。增益 UI 索引 0 / 1 / 2 为低 / 中 / 高，经型号目录映射为设备值。
- TOUCHV2 为五字节双耳半字节配置；支持单击、双击、三击、长按 1 秒 / 3 秒，同耳两种长按互斥。动作 4 / 5（音量）明确标为推断且需实验性开关；未知动作 8–15 仅显示 / 保留读回值，不可选择写入。
- EDGE 直接打开已知 RFCOMM 通道，以带帧 BASIC 应用版本查询确认连接；其他 RFCOMM 型号保留带帧 / 裸 CSR API 探测。固定长度回包增量解析，裸可变长度回包依赖 40ms 静默分段；任意粘包 / payload 内长停顿仍不可靠。BLE 端点仅按已知地址绑定，不按同名自动选择。
- 设备报告 feature 17 / 27 / 30 且状态回读有效时，实验性开放入耳检测、动态低音（仅开关）和左右声道交换；feature 16 的 LDAC / LC3 / LHDC 按各自有效回包独立开放。feature 18 提供空间音频关闭 / 固定 / 头部跟踪，写入后分别确认总开关与头部跟踪。上述新增设置只有协议模拟验证，尚无真机验证。
- EQ（GAIA Music Processing，feature 5）：读取预设列表、当前预设和用户曲线后才开放；选择预设以回读当前预设确认。用户曲线只改各段增益（0.1 dB 步进），频率、Q、滤波器类型与前级增益按读回值原样写回，写入后逐字节回读，不一致时重写一次，仍不一致即报告失败。只有 EDGE、太空漫游2 有社区真机读写证据，其他型号的 EQ 须实验性开关；曲线布局不认识（如 NEKOCAKE）时只读不改。
- 低延迟（仅见 HyperOS 设置）、9ECA 私有服务、双设备详细管理、详细固件信息，以及佩戴 / 充电 / 查找 / 贴合度 / 降噪循环 / OTA 均未支持；EDGE 可读取应用版本，不含固件升级。
- EDGE 固件 1.3.0 在 Windows 上进入 `ControlReady`，可读到电量、降噪、增益及双设备状态；设置写入尚未在真机上发送。其他型号仅有模拟测试。

## 索尼

| 兼容设备 | 对应功能 |
| --- | --- |
| INZONE H9 II、LinkBuds、LinkBuds Clip、LinkBuds Fit、LinkBuds Open、LinkBuds S、MDR-XB950B1、MDR-XB950N1、ULT WEAR、WF-1000X、WF-1000XM3、WF-1000XM4、WF-1000XM5、WF-1000XM6、WF-C500、WF-C510、WF-C700N、WF-C710N、WF-H800、WF-SP700N、WF-SP800N、WF-SP900、WH-1000XM2、WH-1000XM3、WH-1000XM4、WH-1000XM4C、WH-1000XM5、WH-1000XM6、WH-CH520、WH-CH530 series、WH-CH700N、WH-CH720N、WH-CH730N series、WH-H800、WH-H810、WH-H900N、WH-H910N、WH-XB700、WH-XB900N、WH-XB910N、WI-1000X、WI-1000XM2、WI-C100、WI-C600N、WI-H700、WI-SP600N | 电量 / 充电状态（按设备上报）；降噪 / 环境声、预设 EQ（需设备确认） |

索尼控制通道使用需认证的加密 RFCOMM 连接，按设备提供的顺序尝试两个控制服务；握手失败后，下次重试优先换用另一服务，成功后优先复用已验证的服务。两个 RFCOMM 服务都不可用时，最后尝试 MDR 的 BLE GATT 服务（`5b833e20-…`，仅绑定已选耳机的地址）。未收到应答时每 750 ms 重发原帧，最多 10 次后结束会话；兼容先回包、后 ACK 的固件（如 WH-1000XM3 4.5.2）。

耳机以 LE Audio 连接时没有可用的经典 RFCOMM 控制服务，EncoDeck 改用耳机 BLE 上的私有控制服务（`5b833e20-…`）传输同样的 MDR v2 帧。WH-1000XM6 已由贡献者真机验证：握手、电量、降噪读取与切换。Windows 报告的 SDP 通道为 0 而经典链路在线时，WH-1000XM5 / WH-1000XM6 直接尝试已知通道 9，再回退到 BLE。两种方式都打不开时，界面提示在手机上把耳机切回经典音频。

**WH-1000XM5（固件 2.5.1）真机验证**：该固件同样把 `956c7b26-…` 服务的 SDP 协议描述符报成 `RFCOMM:00000000`，Windows 因此拿不到通道号。直接向通道 9 发送 MDR 协议版本请求可收到 ACK，`monitor` 进入 `ControlReady`（MDR v2，33 项功能表）；实测可读到电量、降噪、当前 EQ 预设，以及摘下暂停 / 多点连接 / 说话即对话 / DSEE / 触控开关的状态，降噪 Off ↔ 降噪 双向切换均回读成功（62–211 ms）。该固件会在会话空闲约 10–25 秒后自行关闭 RFCOMM 连接，EncoDeck 按既有重连逻辑重新握手并回到 `ControlReady`。

EQ：LE Audio 下设备只上报预设 id，EncoDeck 按编号显示名称（Off / Game / Heavy / Clear / Hard / Soft / Manual / Custom N；中文界面中关闭、游戏、手动、自定义保持中文）。WH-1000XM6 依据社区记录只应用 Heavy / Clear / Hard / Soft、Manual 与 Custom 预设，其余上报的编号不显示。设备上报 10 段增益时显示频段曲线；手动和自定义预设可调整 10 段增益（−6～+6 dB），写入后回读确认，尚未真机验证。

以下设置均按 [SonyHeadphonesClient](https://github.com/mos9527/SonyHeadphonesClient/tree/4061cf353fd0044e559e9a1f1b7f2faa334d09c6) 的协议定义实现，**按协议实现，未在本项目 Windows 真机验证**；只在耳机的功能表列出且读回有效值后显示，写入后重新读取确认：

| 功能 | 说明与证据 |
| --- | --- |
| 环境声档位：标准 / 聚焦人声，环境声级别 1–20 | 保留设备回包中的其他字段；级别仅在环境声开启时显示。v1 写入帧与 WH-1000XM3 4.5.2 社区抓包一致 |
| 说话即对话（Speak-to-Chat） | v1 / v2 各自布局；WF-1000XM5 6.1.0 社区抓包可解析 |
| 多点连接开关、触控面板开关 | 由耳机上报的通用设置名称（`MULTIPOINT_SETTING`、`TOUCH_PANEL_SETTING`）识别；其他通用设置不作为开关显示 |
| 按键 / 触控功能分配（v2） | 只提供耳机上报的每个按键可选功能；未知功能值显示为“未知”并保留 |
| 自动关机 | 只提供耳机上报的选项；v1 无 15 分钟档 |
| DSEE、摘下暂停（佩戴检测） | 与功能表对应；v2 开关值 0 为开启 |
| 预设 EQ | 名称为空的固件（WF-LC900 2.0.3、WH-1000XM3）按预设编号显示名称：MDR v1 为 Custom / 用户设置 N，v2 为 Manual / Custom N |

- WF-C700N 固件 2.0.5 会确认但不执行降噪 / 环境声写入，EncoDeck 在该版本上不发送写入并提示升级到 2.0.7 或更新版本。
- 选择当前播放设备、多点连接设备列表管理尚未提供；ULT 组合 EQ 不支持。

**连接失败时的复测方法**：先在 Windows 中连接耳机，观察是否出现电量和 `ControlReady`；排查时可暂时断开手机等其他控制客户端。仍失败时导出诊断包，查看 `RFCOMM connecting` 的服务与保护级别、`Sony handshake failed` 是否切换了备用服务，以及 `Sony MDR protocol ... confirmed` 是否出现。能播放音频不代表控制通道可用。

## AKG

| 兼容设备 | 对应功能 |
| --- | --- |
| AKG N400NC、AKG N700NCM2、AKG N200NC、AKG Y600 | 电量 / 充电状态、固件版本，关闭 / 降噪 / 环境感知 / 对话模式，9 个预设 EQ，自动播放 / 暂停（仅耳机回报该状态时）；均需设备回包确认 |
| AKG N700NC | 仅型号识别和素材，暂不提供耳机控制 |
| AKG N5 Hybrid、AKG N9 Hybrid | Airoha RACE 控制，左右耳 / 充电盒电量与充电状态；降噪仅在开启“AKG Hybrid 实验性功能”且读回有效时显示 |

- N400NC 系列使用 `AA` 帧控制层，优先通过 BLE GATT 服务 `65786365-6c70-6f69-6e74-2e636f6d0000` 连接，经典蓝牙 SPP 作为备用。命令与电量位置有 N400NC 社区真机记录（[akg_earbud_control](https://github.com/tthayer/akg_earbud_control/tree/184d2e21542d0f419e4d5789cc555e5c41c9863e)），N200NC / N700NCM2 / Y600 按同一协议实现；**本项目尚未真机验证**。部分耳机的 BLE 外设地址与经典蓝牙地址不同：经典地址最多尝试约 4 秒，找不到控制服务时，EncoDeck 会短暂扫描（约 4 秒）名称与已配对耳机相同或为“名称-LE”的 BLE 设备，且其广播的服务不冲突；**只有恰好一台匹配时才连接**，零台或多台则按控制不可用处理。找到的地址只在本次运行期间记住，不写入设置；该地址连接失败或名称改变时会重新查找。
- 原版 N700NC 使用另一套控制协议，没有足够公开资料，暂不提供控制。
- N5 / N9 Hybrid 先尝试经典蓝牙 RACE / SPP，再尝试 RACE BLE GATT（同样支持上述按名称匹配的 BLE 回退）。电量、充电与盒电量命令有 N9 Hybrid 社区真机记录（[Raito](https://github.com/kalicyh/Raito/tree/5804b657e7d6aa5fcd17d33a3c6f13ce4602086a)）；降噪命令来自同芯片 JBL 耳机的社区记录，未在 AKG 上验证，因此仅为实验性功能。**本项目尚未真机验证。**

## 小米 / Redmi

| 兼容设备 | 对应功能 |
| --- | --- |
| REDMI Buds 6 Pro 电竞版、REDMI Buds 7S、REDMI Buds 8、REDMI Buds 8 Active、REDMI Buds 8 Lite、REDMI Buds 8 Pro、REDMI Buds 8 活力版、REDMI Buds 8 青春版、REDMI Buds 8S、REDMI Headphones Neo、REDMI 头戴降噪耳机、REDMI Buds 6 Pro、REDMI Buds SE、Redmi Buds 4、Redmi Buds 4 Active、Redmi Buds 4 Pro、Redmi Buds 4 哈利·波特版、Redmi Buds 4活力版、Redmi Buds 5、Redmi Buds 5 AAPE、Redmi Buds 5 Pro、Redmi Buds 5 Pro Gaming、Redmi Buds 6 Active、Redmi Buds 6 Lite、Redmi Buds 6 Play、Redmi Buds 6 活力版、Redmi Buds 6 青春版、Redmi Buds 6S、Redmi Buds 6、Xiaomi Air 5、Xiaomi Buds 3、Xiaomi Buds 3 Pro、Xiaomi Buds 3 Star Wars、Xiaomi Buds 3T Pro、Xiaomi Buds 4、Xiaomi Buds 4 Pro、Xiaomi Buds 5、Xiaomi Buds 6、Xiaomi OpenWear Stereo、Xiaomi OpenWear Stereo Pro、Xiaomi 开放式耳机、Xiaomi 开放式耳机 Pro、Xiaomi 真无线降噪耳机 3 迪士尼100周年限定版、Xiaomi 耳夹式耳机、Xiaomi 骨传导耳机2、Xiaomi Buds 5 Pro、Xiaomi Buds 5 Pro Wi-Fi、小米 Air4 SE；另按社区记录的 VID/PID 识别 Redmi Buds 3 / 3 Pro、Redmi AirDots 3 Pro、FlipBuds Pro | 电量与充电状态、固件版本；降噪 / 通透及档位、自适应降噪、预设 EQ、自定义 EQ 曲线、左右耳手势、佩戴状态与佩戴检测开关、查找耳机、自动接听、游戏低延迟、双设备开关、空间音频 / 头部跟踪、空间音频引擎（小米 / 杜比音效）与场景、提示音量（按型号配置与设备回读开放） |

各项功能只在耳机对该设置给出有效回读后才显示，写入一律以回读确认；未识别的手势功能值只显示、不改写。降噪还要求型号已知具备 ANC：Redmi Buds 6 Play、REDMI Buds 8 Active 的固件会应答降噪设置但没有降噪硬件，因此不显示。三档降噪按“轻度 / 均衡 / 深度”、三档通透按“标准 / 人声增强 / 环境声增强”命名，20 档机型显示档位 1–20。查找耳机播放前会重新读取佩戴状态，任一耳机在耳中即拒绝播放，左右耳分别发出播放命令；Redmi Buds 6 Lite 社区记录显示没有查找命令，不提供。

**社区真机证据**（来自下列开源项目作者或测试者的设备，不代表本项目 Windows 真机验证）：

| 型号 | 社区真机记录 | 来源 |
| --- | --- | --- |
| Redmi Buds 6 Play | 鉴权、设备信息 / 电量、预设 EQ、低延迟、查找、手势读写；无降噪 | OpenXia、BudsLink、MiBudsClient（手势回读与同值写入） |
| REDMI Buds 6 Pro | 鉴权、设备信息、手势、降噪档位、空间音频 / 头部跟踪写入、自定义 EQ 读取 | BudsLink（PR #110 会话记录） |
| Redmi Buds 5 Pro | 电量、降噪 / 强度 / 通透模式、EQ、手势、查找、双设备等 | BudsLink（固件 4.3.8.8 降噪往返）、Gadgetbridge、WinMi-Buds |
| REDMI Buds 8 Lite | 电量、降噪、EQ、手势、查找、双设备等 | BudsLink |
| REDMI Buds 8 Pro（2717/50E3，固件 1.2.3.6 / 1.2.3.7） | 设置读取、降噪模式与强度写入回读；其他写入未验证 | redmi-buds-bar（robin-liquidium） |
| REDMI Buds 8 Active（M2537E1） | EQ / 自定义 EQ、手势、佩戴状态、双设备、查找；降噪设置会应答但无效 | mebuds |
| REDMI Buds 8 | 降噪 | redmi-buds-bar（ChristianVeneko） |
| Redmi Buds 6、REDMI Buds 7S、小米 Air4 SE | 电量、EQ、左右耳手势、查找、佩戴状态 | android_packages_apps_XiaomiTWS |

其余型号的上述功能为**按协议实现**：协议格式与社区记录一致并有模拟设备测试，尚未有真机记录。本项目尚未在 Windows 上用小米 / Redmi 耳机实测，暂不支持降噪循环编辑、贴合度检测与固件升级。

小米 / Redmi 耳机双连时，电脑与手机可能争用控制通道。EncoDeck 首次读取电量和双连开关后，若确认双连已开启，便释放通道并记住这副耳机的状态。之后启动或重连时，EncoDeck 会优先让手机 App 使用控制通道。需要在电脑上操作时，在主页或快捷面板点击“读取耳机设置”。读取或修改期间手机 App 可能短暂断开，操作结束后 EncoDeck 立即释放通道。如果已在手机上关闭双连，手动读取一次即可恢复自动读取。

## 漫步者

| 兼容设备 | 对应功能 |
| --- | --- |
| EDIFIER W820NB | 电量、降噪、通透；环境声音量 −3～+3、游戏模式、定时关机（耳机回读后显示） |
| EDIFIER W820NB 双金标版 | 同 W820NB，另有按键循环模式和预设音效（经典 / 流行 / 古典 / 摇滚） |
| EDIFIER W200BT Plus | 电量；预设音效、定时关机（耳机回读后显示）；无降噪 |
| EDIFIER W200BT | 电量、降噪、通透 |
| EDIFIER W860NB PRO | 电量；深度 / 舒适 / 防风降噪、环境声、关闭 |
| EDIFIER W830NB | 电量；深度 / 舒适 / 宽频 / 防风降噪、环境声（−3～+3）、关闭；预设音效（经典 / 流行 / 古典 / 摇滚）；场景模式（音乐 / 游戏 / 空间音效），回读确认后直接提供 |
| 漫步者・花再 Free Pro | 头戴式单电量；降噪 / 环境声、预设音效（经典 / 流行 / 古典 / 摇滚）、游戏模式。固件 3.0.0，Windows 11 x64 真机回读通过。 |
| 漫步者・花再 Evo Pro | 左右耳电量；降噪、防风降噪、环境声、关闭 |
| EDIFIER FitBuds Turbo | 左右耳电量；降噪、防风降噪、环境声、关闭；游戏模式 |
| EDIFIER FitClip Ultra | 左右耳电量、游戏模式；无降噪 |
| EDIFIER X5 Pro | 左右耳与充电盒电量；降噪、环境声、关闭；游戏模式和佩戴检测开关为实验功能 |
| EDIFIER Atom Max 2.0 | 头戴式单电量。降噪、环境声和游戏模式需耳机返回可识别的状态，并在「设备」启用实验性功能。待真机验证 |
| EDIFIER Lolli Pro 5 | 左右耳与充电盒电量；自适应 / 深度 / 舒适 / 防风降噪、环境声（−3～+3）、关闭；预设音效（纯正 / 动感 / 人声 / 重低音）；发烧友（EQ 组 56 第 5 档，即自定义 EQ 本身：4 段可调，每段频点范围 20–200 / 201–2000 / 2001–4000 / 4001–6000 Hz，增益 −3～+3 dB 步长 0.5 dB，Q 0.7～2.0 步长 0.1，耳机端存储并回读确认）；场景模式（音乐 / 游戏 / 空间音效）；定时关机（10 / 20 / 30 / 60 / 90 分钟）；提示音量（0～15）；左右耳双击 / 三击 / 长按手势（7 种功能）；LDAC 音质（96 kHz / 44.1·48 kHz / 关闭，切换后耳机重启并自动重连）；压感灵敏度（0～15）；佩戴检测三档。Windows x64 真机逐项回读与写入恢复验证通过。 |
| EDIFIER Lolli ANC、EDIFIER Lolli Air、EDIFIER Lolli Pro SE、EDIFIER Lolli5 ANC、EDIFIER Atom Lace、EDIFIER Atom ANC | **仅在 Edifier Lolli Pro 5 上测试过**：同代 Lolli / Atom 真无线型号按 Lolli Pro 5 的 BES v2 明文协议做实验性外推，全部控制默认关闭；需在「设备」页启用实验性功能，并收到对应回读确认后才显示，本型号未实测 |
| EDIFIER Lolli 3、EDIFIER Lolli3 ANC、EDIFIER LolliPods 2022、EDIFIER Lolli Pro 2、EDIFIER Lolli Pods Pro、EDIFIER LolliClip、EDIFIER ATOMBUDS at03、EDIFIER Atombuds AS02、EDIFIER AtomBuds、EDIFIER ATOMBUDS A1、EDIFIER Lolli Pro 3、EDIFIER Lolli Pro 2S、EDIFIER Atom Max、EDIFIER AtomBuds Plus、EDIFIER Lolli Pro 3i、EDIFIER Atom Dot、EDIFIER LolliClip AI、EDIFIER Atom CC、EDIFIER Atom Evo、EDIFIER LolliClip SE | 左右耳与充电盒电量；降噪 / 通透仅在耳机回读确认后显示 |

花再 Free Pro 使用漫步者私有 RFCOMM 服务。蓝牙名称须带漫步者、EDIFIER 或花再前缀；不匹配裸名 Free Pro。Windows 上已验证握手、设置切换与恢复、重新连接和轮询。未开放降噪关闭、环境声档位、自定义 EQ 或空间音频。参见[协议证据第 14.1 节](PROTOCOL_FINDINGS.md)。

真无线型号按型号使用 SPP 或 GATT 控制通道（Lolli Pods Pro 仅 GATT），连接后先用只读状态查询协商帧版本，不发送控制命令试探。电量来自 TWS 状态查询，离线（0）和不可用（255）不显示为 0%；只有单耳在线时不保留另一耳的旧读数。Lolli / Atom 等 20 款目录真无线型号未真机验证，暂不支持充电状态、降噪档位和 EQ；Lolli Pro 5 已单独完成真机验证并开放完整控制；另有 6 款同代型号作为实验性候选外推 Lolli Pro 5 协议（仅在 Edifier Lolli Pro 5 上测试过，本型号未实测）。

头戴与社区记录型号的证据：W820NB、W820NB 双金标版、W200BT Plus 有社区真机测试或完整抓包（mEDIFIER、Macifier）；W860NB PRO、花再 Evo Pro、FitBuds Turbo、FitClip Ultra 有社区真机记录（HyperEars）；W830NB 有社区真机抓包（devicePEQ，BES 新协议、异或编码与预设音效）和用户在 [#18](https://github.com/TIANLI0/EncoDeck/issues/18) 记录的降噪、环境声档位与场景模式上报，用户已在 1.15.0-beta.3 确认场景切换提示音、界面回显与按键同步正常，场景模式不再需要实验开关；环境声逐档写入仍待新版真机复测；X5 Pro 有社区贡献者的电量与降噪测试（BudsLink），游戏模式和佩戴检测没有应答样本，因此只在开启实验功能后提供。除上述 W830NB 用户反馈外，EncoDeck 未在这些型号上真机验证。

- 每项设置都先查询，耳机给出有效应答后才显示；写入后再次查询确认，耳机未采用时提示失败并保留原值。
- 定时关机只提供 5 / 15 / 30 分钟、1 / 3 小时与关闭；关闭使用单独的取消命令，不会发送 0 分钟（会立即关机）。
- BES 新协议型号的数据按型号使用明文或异或编码；W860NB PRO、W830NB 切换降噪后若回读未应答（提示音播报期间），会延后约 2 秒重试一次。
- 漫步者全系列不显示充电状态（没有可靠的充电标志证据）；除 Lolli Pro 5（已实测）及 6 款实验性候选（仅在 Edifier Lolli Pro 5 上测试过，需开启实验开关并等待回读确认）外，真无线耳机的 EQ 和手势写入没有应答样本，暂不提供。

## 三星 Galaxy Buds

依据 [HeyBuds](https://github.com/abaichuan1017/HeyBuds) 的协议实现移植，**按协议实现，未真机验证**（仅字节向量与模拟设备测试）。

| 兼容设备 | 对应功能 |
| --- | --- |
| Galaxy Buds2、Galaxy Buds2 Pro | 电量、充电状态（仅状态数据含充电字段的版本）、降噪、通透、预设 EQ、触控操作开关（关闭即锁定触控） |
| Galaxy Buds4 Pro | 电量、降噪、通透、自适应、降噪档位（5 档）、预设 EQ |

使用现代 SPP 控制服务，连接后先读取完整状态，降噪、EQ、降噪档位和锁定触控都在读到有效状态后才显示；写入后重新读取状态确认，通用应答或通知不算设置成功。锁定触控按最新状态保留各手势原有设置。仅匹配上表完整型号名（可带配对后缀），Buds FE、Buds3 等其他型号不套用；自定义 EQ、手势设置、旧代协议和固件升级不在范围内。Buds4 Pro 的充电字段尚无可靠资料，暂不显示充电状态。

## Google Pixel Buds

依据 HeyBuds 的协议实现移植，**按协议实现，未真机验证**。

| 兼容设备 | 对应功能 |
| --- | --- |
| Pixel Buds Pro、Pixel Buds Pro 2 | 电量、充电状态、降噪、通透、预设 EQ（5 组）、固件信息 |

连接后只用读取请求探测控制路由，降噪与 EQ 在读到有效设置后才显示，写入以重新读取的结果为准。电量来自耳机持续推送的状态；未上报的部件（如不在盒中时的充电盒）显示为未知。自适应模式、自定义 EQ 曲线和其他 Pixel 型号暂不开放。

## Bose

依据 HeyBuds 的协议实现移植，**按协议实现，未真机验证**。

| 兼容设备 | 对应功能 |
| --- | --- |
| Bose QuietComfort 45、Bose QuietComfort Ultra Headphones (2nd Gen) | 电量、固件信息、安静 / 感知模式切换 |

使用 Bose 专用控制服务；只有设备的模式列表中确认存在内置“安静”和“感知”模式时才提供切换，用户自定义模式显示为未知且不被改写。降噪强度（0–10）、EQ 暂不支持。QuietComfort Ultra Earbuds (2nd Gen) 需要安全 BLE 控制通道且左右耳电量对应关系尚未确认，暂不支持。

## Nothing / CMF

依据 HeyBuds 的协议实现移植，**按协议实现，未真机验证**。

| 兼容设备 | 对应功能 |
| --- | --- |
| Nothing Ear (a)、Nothing Headphone (1)、CMF Buds 2、CMF Buds Pro 2 | 电量、充电状态、降噪、通透、预设 EQ、固件信息 |

连接后先读取型号代码，与名称对应的型号一致才建立会话。降噪与 EQ 在读到有效状态后才显示，写入以新的读取结果确认。CMF Buds 2 的 EQ 需固件 1.0.1.50 及以上；Headphone (1) 仅在高级 EQ 关闭时提供预设。CMF Buds Pro 2 的充电盒电量编号存在资料冲突，暂显示为未知。降噪强度、高级 / 自定义 EQ、空间音频、低延迟和双设备管理暂不开放。

## 未列出的型号

| 系列 | 对应功能 |
| --- | --- |
| OPPO / 一加 / realme / DIZO | 尝试通用协议；按返回的产品 ID 识别，未知产品仅提供基础状态 |
| vivo / iQOO、华为、漫步者、荣耀 | 尝试各品牌通用协议，基础状态以设备实际应答为准 |
| Xiaomi / Redmi | 按系列名称尝试鉴权、电量及已实现配置；名称不在目录中时按设备报告的 VID/PID 识别；仍无法识别的型号不开放猜测的降噪、EQ 预设或降噪档位 |
| Sony / AKG、三星、Google、Bose、Nothing / CMF | 无通用型号兜底；仅匹配上表内置名称 |

通用识别不保证兼容。设备素材可用不代表控制可用；小米、华为、索尼、AKG 暂未达到 OPPO 的全部功能覆盖。

## 森海塞尔与 USB 2.4G 接收器

森海塞尔内置 13 个 GAIA v3 配置，支持电量、固件和型号读取，含 RFCOMM / BLE 回退。连接后先按型号注册通知（`0x0007`），每项功能都要有效回读后才开放，写入以 ACK 加回读一致为准。

**头戴耳机（MOMENTUM 4 / MOMENTUM 5 / ACCENTUM / ACCENTUM Plus / HDB 630）** 依据 [momentum4-control](https://github.com/Ariazonaa/momentum4-control/tree/17aeea90ce12ffbb4521df1832b22de0bc08c666)（社区真机：MOMENTUM 4 固件 3.37.3 / 3.38.3、MOMENTUM 5 固件 6.21.5）、[momentum-menu](https://github.com/andr3-santos/momentum-menu/tree/4dbe1c445198ea9b706934c90e75bc4a4bc69fe9) 与 [m4-companion](https://github.com/Zhengyang-Liu/m4-companion/tree/a112469044103bf26fe7eea51905a974bbd44f78) 实现，**本项目未在真机验证**：

| 型号 | 当前范围 |
| --- | --- |
| MOMENTUM 4 | 关闭 / 降噪 / 自适应降噪 / 通透、标准 / 抗风噪；Smart Pause；声音模式（关闭 / 播客 / 用户 EQ）与五段用户 EQ（固件 3.x 起；2.x 不查询也不显示）；已配对设备列表，可连接列表中未连接的设备 |
| MOMENTUM 5 | 同上（八段用户 EQ，段数与频点以耳机回读为准）；已配对设备列表只读 |
| ACCENTUM Plus | 降噪 / 自适应 / 通透、抗风噪、Smart Pause、用户 EQ；已配对设备列表只读 |
| ACCENTUM | 降噪 / 通透；ANC 模式表读回全零且不接受写入，故无抗风噪 / 自适应，也无用户 EQ；已配对设备列表只读 |
| HDB 630 | 降噪 / 通透 / 抗风噪 / 自适应、Smart Pause、用户 EQ；固件版本读取 `0x1202`（社区真机：[hdb630-control-macos](https://github.com/hatemosphere/hdb630-control-macos) 在固件 3.33.3 上写入并回读；本项目按协议实现） |

- 头戴耳机的通透需在降噪开启时才生效，关闭降噪后通透标志可能仍保留，界面按“降噪关 = 关闭”显示。
- 已配对设备只以序号标识（无蓝牙地址）。连接前重新读取列表，确认序号、名称唯一不变、本机仍是控制端且尚有空闲连接位，否则不发送；连接后轮询该设备状态并再次读取列表确认。**断开与删除配对永远不发送**：部分固件上的“断开”会清除该设备的配对。断开或移除请在对应设备的蓝牙设置中操作。
- 未知声音模式（个性化、参数 EQ 等）只显示原始值，不会改写。BTD 700 接收器与 HDB 630 的参数 EQ 尚未适配。

**MOMENTUM TW 4** 新增独立控制适配：

- 降噪 / 关闭 / 通透；读取 ANC 模式成功后提供标准降噪 / 抗风噪。
- Smart Pause（佩戴检测 / 摘下自动暂停）、耳机低延迟模式。
- 左右耳单击、双击、三击和长按自定义；按型号动作约束提供播放、切歌、音量、语音助手、降噪 / 通透与触控锁定切换。通话手势不开放改写，未知动作保留显示。
- 各项功能分别在有效回读后开放；写入要求 ACK 与实际状态回读一致。注册 ANC 与通透两个通知域，跟随手机 / 耳机端操作；保存的通透等级不会误判成已开启通透。
- 按协议实现（未真机验证）：用户 EQ 与声音模式（与头戴同一套命令）、已配对设备列表（只读）、查找耳机（左右耳分别响铃，以耳机回报的响铃状态为准，50 秒后自动停止；TW4 不回报佩戴状态，响铃前总是先确认）。

依据 TW4 型号配置和第三方 TW4 真机协议记录实现，查找耳机命令参考 [smartcontrol-linux](https://github.com/gabors0/smartcontrol-linux/tree/786b3963a562c620067b87cf81dc01768ed8d217) 的协议记录，已覆盖模拟设备读写与异常回包测试、WinUI 页面截图检查。**尚未在本机 TW4 真机验证**（截图中的 5.19.1 为用户提供的信息），不宣称双设备连接切换、贴合度检测或固件更新已适配。其他真无线型号不继承 TW4 的控制命令。

HECATE、DAREU、RAPOO 共 18 个 USB 型号记录，支持接收器识别、标准 HID 百分比电量（仅设备实际声明时）；HECATE G3 Max 另有专用查询（见下节）。不代表完整厂商控制。接收器存在不证明耳机无线已连接。

## USB 2.4G 专用查询

下表型号按精确 VID/PID 和 HID 集合发送只读查询；其他 USB 型号只提供识别和条件性标准电量。“社区真机”表示参考项目在真实设备上读到过正确的电量或状态；**EncoDeck 本身尚未在这些耳机上真机验证**。

| 型号 | 接收器 / HID 集合 | 读取内容 | 证据 |
| --- | --- | --- | --- |
| 迈从 X9 | `3837:6045`，`ff90:0001` | 电量 | 社区真机（[HeadsetControl #563](https://github.com/Sapd/HeadsetControl/pull/563)，Windows 下 20 / 50 / 60%）；充电时耳机退出 2.4G，读不到数据 |
| 迈从 V9 PRO | `291D:385D`，`ff90:0001` | 电量 | 社区真机（[mchose-battery](https://github.com/Tensyd/mchose-battery)）；充电状态未确认，不显示 |
| 雷蛇 BlackShark V2 Pro (2020) | `1532:0528`，`ff00:0001` | 电量（充电中的电量不可靠，不显示） | 社区真机（[HaloBattery](https://github.com/HeyOkay/HaloBattery)） |
| 雷蛇 BlackShark V2 Pro (2023) | `1532:0555`，`ff00:0001` | 电量、充电线 | 社区真机（HaloBattery；[OpenRazer #2862](https://github.com/openrazer/openrazer/pull/2862) 多位测试者，固件 2.4–2.6） |
| 雷蛇 Barracuda Pro | `1532:053A`，`ff00` | 电量、充电线 | 社区真机（HaloBattery） |
| 雷蛇 Barracuda | `1532:053C`，`ff00` | 电量、充电线 | 社区真机（[razer-barracuda-2.4-linux](https://github.com/TarikTopalovic/razer-barracuda-2.4-linux)，Linux） |
| 雷蛇 Barracuda X | `1532:0550` / `0552`，`ff00:0001` | 无线连接、电量、充电线；`0550` 另有 EQ 预设、自定义 EQ、勿扰、自动关机 | 见下节 |
| HyperX Cloud Alpha 2 | `03F0:08BE`，`ff13:ff00` | 电量 | 社区真机（HaloBattery）；充电标志未确认，不显示 |
| HyperX Cloud III S Wireless | `03F0:02CC` / `06BE`，厂商集合 | 电量、充电 | 社区真机（HaloBattery）；只发给描述符声明了输出报告 `0C` 的厂商集合，回答若出现在其他集合会读不到 |
| SteelSeries Arctis Nova 7 | `1038:22A1`，`ffc0:0001` | 无线连接、电量、充电 | 社区真机（HaloBattery）；其他 Nova 7 PID 不读取 |
| JBL Quantum 910 Wireless | `0ECB:2088`，`ff13:0001` | 耳机开关机、电量 | 社区真机（HaloBattery）；不发送任何命令，只在每次刷新的 1.5 秒内接收耳机主动上报，电量通常只在接上充电器时上报 |
| Logitech G PRO X 2 LIGHTSPEED | `046D:0AF7`，`ffa0:0001` | 无线连接、电量、充电 | 社区真机（HaloBattery #103）；只调用功能列表与电量读取 |
| 漫步者 HECATE G3 Max | `35BB:A226`，接口 3 集合 3（报告 `D0`） | 无线连接、电量 | 社区真机（[NPS.HecateBattery](https://github.com/SnowDreamXUE/NPS.HecateBattery)）；关机时接收器仍回包，按链路标志显示未连接而不是 0%；充电状态未确认 |
| 雷蛇 BlackShark V3 / V3 Pro | `1532:057A` / `0577` | 仅识别 | 社区资料中的电量请求格式前后不一致，频繁查询还曾导致无线链路重置，暂不发送任何命令 |

- 只向精确 VID/PID 和 usage page / usage 的 HID 集合发送；资料未给出 usage 的型号（Cloud III S、G3 Max）还要求该集合在描述符中声明对应的 64 字节输出报告，G3 Max 只用接口 3 集合 3。
- 电量只显示设备直接报告的 0–100，不估算、不截断；无有效回答时清除旧数据。接收器插着不代表耳机已开机。
- 雷蛇 PA 接收器（BlackShark V2 Pro 2023、Barracuda、Barracuda Pro）读数前进入远程模式（`E1 01`），结束后无论成败都发送 `E1 00` 释放。

### Razer Barracuda X

Barracuda X 2022 有两种接收器，转发给耳机的命令相同，HID 封装不同：

- **替换接收器 `1532:0550`（YS-Tech）**：采用 [barracuda-x-battery](https://github.com/nightdevx/barracuda-x-battery) 在该接收器上真机测试的流程：`E1 01` 选择耳机路由 → 电量 `21` → 充电线 `2A` → `E1 00` 释放。不再发送未经真机确认的握手与 `E3` / `E0`；接收器报告忙时最多重发 5 次。耳机回答电量即视为已连接，没有回答时不判断连接状态。
- **Macronix 接收器 `1532:0552`**：依据[公开协议记录](https://github.com/leag/razer-barracuda/blob/main/docs/PROTOCOL.md)：握手 → `E3` 查询无线连接 → `E0` 确认本地路由（不接管其他程序正在使用的路由）→ `E1` 暂选耳机路由 → `21` / `2A`；结束后无论成败都恢复本地路由。社区尚无 0552 的真机读数确认。
- 只向精确 VID/PID、usage page `ff00`、usage `1` 的 HID 集合发送查询。USB 枚举不算无线连接；充电线已连接不代表充电完成。
- 其他年份的 Barracuda X、Chroma 仅识别；不启用游戏模式（2.4G 下耳机接受但不生效）、配对或固件写入。

查询失败时，日志会记录卡在哪一步（握手、`E3`、`E0`、`E1`、`21`、`2A`）以及 HID 集合信息，不记录个人数据。连接接收器后可运行：

```powershell
dotnet run --project tools/EncoDeck.Probe -- usb-devices
```

### 耳机设置

下列写入已按社区真机记录实现，并有字节向量与模拟会话测试，均未经 EncoDeck 真机验证。界面只开放 Barracuda X `1532:0550`；BlackShark V2 Pro (2023) 的设置仍只在协议层实现，界面不提供。

- **Barracuda X `0550` 的界面**：耳机无线连接（电量有应答）后读取设置，只显示读回有效的项：EQ 预设与 10 段自定义 EQ 在“声音”页（自定义为单一固定槽位，频段显示为 -5 至 +5），勿扰开关在“连接”页的“连接设置”中，自动关机在“控制”页的“通用”中，首页 EQ 行显示当前预设。耳机关机、离开范围或接收器拔出后这些设置随即隐藏。
- 写入时先发送、再读回，读回一致才显示新值；不一致或失败时控件回到耳机实际报告的值，并显示错误提示。每次会话结束都会发送 `E1 00` 释放路由（出错或取消时也一样）。设置读写与电量轮询共用同一把锁，不会在同一 HID 句柄上交错；每次会话单独打开、关闭句柄。拖动 EQ 频段时停止 300 ms 后才写入，排队期间只发送最新的一组值。
- 已显示的设置每 5 分钟、手动刷新或写入未确认后会重新读取，以反映在其他设备上做的更改；无法识别的预设值按原值显示，不猜测。

| 型号 | 设置 | 证据 |
| --- | --- | --- |
| Barracuda X `1532:0550` | EQ 预设（默认 / 游戏 / 音乐 / 电影 / 自定义）、10 段自定义 EQ（0–10，5 为平直）、勿扰、自动关机（关 / 5 / 15 / 30 / 45 / 60 分钟） | 社区真机（barracuda-x-battery，全部设置读回确认） |
| BlackShark V2 Pro (2023) `1532:0555` | EQ 预设（含 5 个电竞预设）、麦克风监听开关与 1–10 级、勿扰、自动关机（关或 15–60 分钟） | 社区真机（OpenRazer #2862、[blackshark-control](https://github.com/AbdullahSAhmad/blackshark-control)，固件 2.4–2.6） |

- 写入前校验取值范围，超出范围的值不会发送；写入后必须读回相同的值才算成功，确认回答本身不算。
- BlackShark 跨预设家族切换时第一次只切换家族，因此最多重复 4 次直到读回一致；自定义 EQ 频段需要多次锁存且各资料的范围不一致，暂不写入。
- 0552 接收器、Barracuda（`053C`，设置无法读回）和 BlackShark V3 系列不写入，界面也不提供设置，仅读取电量与充电状态。

## 荣耀耳机

10 个型号档案，其中 HONOR CHOICE Earbuds X5s Pro 已在真机上验证，其余型号 EncoDeck 尚未在荣耀真机上验证；新型号不继承旧型号的控制能力。

| 兼容设备 | 对应功能 | 真机依据 |
| --- | --- | --- |
| HONOR Earbuds 2 SE / 2 Lite | 电量、充电状态、降噪、通透、佩戴检测开关 | 电量、降噪、佩戴检测（OpenFreebuds 用户以 FreeBuds 4i 配置实测） |
| HONOR Earbuds 3 Pro | 电量、充电状态、降噪、通透、降噪档位、佩戴检测开关、双设备连接 | — |
| HONOR Earbuds 3i、HONOR Earbuds 3i 尊享版 | 电量、充电状态、降噪、通透、佩戴检测开关、耳机返回预设后的 EQ | — |
| HONOR Earbuds X3i | 电量、充电状态、耳机返回预设后的 EQ | — |
| HONOR Earbuds X5 | 电量、充电状态、佩戴检测开关、双设备连接、耳机返回预设后的 EQ | — |
| HONOR Earbuds X3 | 型号识别 / 素材；Milan BLE 控制未移植 | — |
| HONOR CHOICE Earbuds X5 | 电量、充电状态、降噪 / 通透 / 关闭 | 全部列出项（[Nezerkill/honor-earbuds](https://github.com/Nezerkill/honor-earbuds/tree/13550440b50ebb51af501c737b418021d68253e2)，Linux） |
| HONOR CHOICE Earbuds X5 Pro | 电量、充电状态、降噪 / 通透 / 关闭 | 社区工具（[TeskiOke/HonorEarbuds](https://github.com/TeskiOke/HonorEarbuds/tree/5339563383e819f8f5ca6afcd4b397b6fd167cc4)，Windows / Android），未逐项标注实测 |
| HONOR CHOICE Earbuds X5s Pro（USFY） | 电量、充电状态、降噪（智能 / 轻度 / 中度 / 深度）、通透、预设 EQ、LDAC 开关、空间环绕声开关、长按降噪循环、双击 / 三击手势、固件信息 | 全部列出项（真机验证，固件 1.1.64.2，协议依据 [shui-tiao/my-x5s-pro](https://github.com/shui-tiao/my-x5s-pro)） |

- 写入均以回读确认。耳机对写入的应答（TLV 1 = 0，或与华为相同的结果码 100000）只表示已收到。降噪模式按钮会保持耳机当前的降噪档位。
- HONOR CHOICE 是使用 BES 方案的独立系列，查询不带参数、降噪写入只有一个字节，与名称相近的 HONOR Earbuds X3 / X5 档案互不通用。社区记录在 Linux 上直接打开 RFCOMM 通道 18 / 12，EncoDeck 通过标准串口服务（SPP）查找通道；X5 Pro 的社区 Windows 工具同样经 SPP 服务连接。X5 Pro 的硬件 EQ 没有可回读的状态，未开放。
- X5s Pro 是 Wingcloud 方案，与上表 X5 / X5 Pro 的档案互不通用。连接时先发 4 帧握手（`01 27` → `01 3A` → `01 3E` → `01 07`），缺任何一帧耳机都会静默忽略后续 `2B xx` 命令。电量来自 `01 27` 包络的周期推送（`2B 39` 查询在此固件不应答），固件版本来自 `01 07` 的 tag 7。降噪档位、EQ、LDAC、空间环绕声和手势走 `01 39` / `01 3A` 属性通道，写入都会读回确认；切换 LDAC 时耳机重启蓝牙，此时写入值直接采信、由连接恢复后的首次读取校正，空间环绕声随之自动关闭（两者互斥）。

## 弱水时砂（ROSE）

1 个型号档案，已完成 Android 官方 App 取证与 Windows 11 x64 真机验证；新型号不继承已验证型号的控制能力。

| 兼容设备 | 对应功能 | 真机依据 |
| --- | --- | --- |
| ROSE Ceramics MK2 | 左 / 右耳与充电仓电量、固件信息、噪声控制（关闭 / 降噪[深度 / 中度 / 轻度] / 抗风噪 / 通透）、预设 EQ（HIFI / POP / ROCK）、游戏模式 | 全部列出项（2026-12-20，固件 `160`，Android 16 RoseLink 3.8.6 取证 + Windows 11 x64 经由 EncoDeck 正式运行时完成写入、独立回读、恢复基线、重连与 35 秒轮询验证） |

- 控制通道为经典蓝牙 RFCOMM 私有服务 `0cf12d31-fac3-4553-bd80-d6832e7b3931`（SDP 通道 6），不干预 Windows LE Audio 策略。
- 仅精确匹配带 `ROSE` / `RoseTechnics` / `弱水时砂` 品牌前缀的 `Ceramics MK2`，拒绝裸名与其他 Ceramics 型号。
- 充电状态、自定义 EQ、触控自定义、双设备连接开关、无损编解码切换、查找设备、OTA 与恢复出厂未开放。

## QCY

1 个型号档案，已完成 Android 官方 App 对照取证与 Windows 11 x64 真机验证；新型号不继承已验证型号的控制能力。

| 兼容设备 | 对应功能 | 真机依据 |
| --- | --- | --- |
| QCY Crossky C50S | 左 / 右耳与充电仓电量（仓外上报 `0` 时隐藏）、固件版本、游戏模式、空间音效（关 / 开）、提示音音量（较小 / 中等 / 较大） | 全部列出项（2026-12-20，固件 `V2.3.4`，Android 16 QCY 4.2.5 对照 + Windows 11 x64 经由 EncoDeck 正式运行时完成写入、独立回读、恢复基线、重连与 35 秒轮询验证） |

- 控制通道为伴生 BLE 设备 `QCY Crossky C50S-APP` 的私有 GATT 服务 `0000a001-0000-1000-8000-00805f9b34fb`（广播服务 UUID 为 `0xFEE8`，非 `0xA001`；不要求配对），不干预 Windows LE Audio 策略。
- 仅精确匹配 `QCY Crossky C50S`（规范化为 `qcycrosskyc50s`），拒绝裸名、`QCY ArcBuds Lite` 与相近型号。
- 仅在耳机位于充电仓内/刚上报时显示充电盒电量；无充电标志位，`ChargingStatus` 为 `Unsupported`。
- 主动降噪（耳夹开放式无 ANC）、EQ 预设与自定义 EQ、动态 EQ、自适应音量、LDAC、双设备连接、睡眠模式、触控自定义、声道平衡、查找耳机、OTA 与恢复出厂未开放。

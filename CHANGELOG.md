# 更新日志（CHANGELOG）

本文件记录 EncoDeck 每个版本的用户可见变化，格式参考 [Keep a Changelog](https://keepachangelog.com/zh-CN/1.1.0/)，版本号遵循 [语义化版本](https://semver.org/lang/zh-CN/)。每个版本按“新增 / 改进 / 修复 / 移除”分类；自 1.15.0 起，每个版本先列中文，分隔线下是对应的英文。

This file records the user-visible changes of every EncoDeck version (Keep a Changelog, Semantic Versioning). Since 1.15.0 each version lists the Chinese notes first and the English ones below the divider.

## [1.21.0-beta.1] - 2026-12-28 · 耳机连接与空间音频 / Headset connectivity and spatial sound

### 新增

- **漫步者 Atom Max 2.0** 按头戴式耳机显示单一电量。耳机返回可识别的状态后，在「设备」中启用实验性功能即可试用降噪、环境声和游戏模式。控制效果还需真机验证（[#37](https://github.com/TIANLI0/EncoDeck/issues/37)）。
- **华为 FreeBuds Pro 3** 未报告独立空间音频模式时，可在「音效 → 空间音频」为当前耳机的立体声输出开关 Windows Sonic。头部跟踪仍需兼容的华为手机或平板（[#25](https://github.com/TIANLI0/EncoDeck/issues/25)）。

### 改进

- 针对 **realme Buds Air6** 在经典蓝牙下能识别但无法控制的问题，调整了连接方式和首次握手时机。握手超时后会重新建立控制连接，欢迎使用遇到问题的设备复测（[#36](https://github.com/TIANLI0/EncoDeck/issues/36)）。
- 将 Windows App SDK 更新至 2.7.2，Vortice 图形和视频组件更新至 3.9.0。未安装所需运行时的电脑会自动使用自包含版。

---

### Added

- **EDIFIER Atom Max 2.0** now shows a single battery level. Once the headset reports a recognized state, enable experimental features under Devices to try noise cancellation, ambient sound and gaming mode. These controls still need testing on hardware ([#37](https://github.com/TIANLI0/EncoDeck/issues/37)).
- If **HUAWEI FreeBuds Pro 3** do not report an independent spatial audio mode, go to Sound → Spatial audio to switch Windows Sonic on or off for the earbuds’ stereo output. Head tracking still requires a compatible Huawei phone or tablet ([#25](https://github.com/TIANLI0/EncoDeck/issues/25)).

### Improved

- For **realme Buds Air6** detected over Classic Bluetooth with unresponsive controls, EncoDeck now adjusts how it connects and when it sends the first handshake. It opens a fresh control connection after a timeout. Feedback from affected devices is welcome ([#36](https://github.com/TIANLI0/EncoDeck/issues/36)).
- Updated the Windows App SDK to 2.7.2 and Vortice graphics and video libraries to 3.9.0. The installer automatically uses the self-contained build on PCs without the required runtimes.

## [1.20.0] - 2026-12-26 · 自定义耳机外观与颈椎健康 / Custom artwork and neck health

### 新增

- 在「设置 → 耳机外观」选择照片、GIF、WebP、短视频或欢律弹窗包，预览后即可应用。通用弹窗适用于没有专属弹窗的耳机，未连接时也能设置（[#32](https://github.com/TIANLI0/EncoDeck/issues/32)）。
- 在「实验室」开启「颈椎健康」后，侧边栏会显示「健康」。支持的耳机会自动同步最近 7 天的姿态记录，可按日、按小时查看佩戴和低头时长。已校准的耳机可直接使用。记录在本机加密保存，关闭实验功能后清除。
- 支持独立防风噪的固件会在「主页 → 噪声控制」显示开关，关闭后保留原降噪模式。
- 新增对漫步者・花再 Free Pro、弱水时砂 ROSE Ceramics MK2 和 QCY Crossky C50S 的支持。赞助页面新增 PayPal 和银行卡支付。

### 改进

- 弹窗画面会自动适配，可拖动、缩放、旋转或显示全图，也能单独设置首页图片、动画和深色模式。默认弹窗由 EncoAPI 提供。

### 修复

- 修复部分透明 WebP 动画出现黑底的问题，包括 OPPO Enco Free4 丹拿版的连接弹窗（[#35](https://github.com/TIANLI0/EncoDeck/issues/35)）。

---

### Added

- Choose a photo, GIF, WebP, video or HeyMelody pack in Settings and preview it before applying. A shared popup covers earbuds without their own popup ([#32](https://github.com/TIANLI0/EncoDeck/issues/32)).
- Enable Neck health in Labs for automatic syncing and a Health tab. View up to seven days of wear and head-down time by day or hour. Existing earbud calibration is recognized. Local records are encrypted and cleared when you turn the feature off.
- On supported firmware, switch wind noise reduction off without changing the noise control mode.
- Added support for EDIFIER Free Pro, ROSE Ceramics MK2 and QCY Crossky C50S, plus PayPal and card sponsorships.

### Improved

- Reposition, zoom, rotate or fit the full image. Customize Home artwork, animations and dark mode separately. Default popups come from EncoAPI.

### Fixed

- Fixed black backgrounds in transparent WebP animations, including the OPPO Enco Free4 Dynaudio popup ([#35](https://github.com/TIANLI0/EncoDeck/issues/35)).

## [1.20.0-beta.1] - 2026-12-23 · 自定义弹窗与三款新耳机 / Custom popups and three new headsets

### 新增

- 「设置 → 自定义素材」支持为当前耳机导入图片、动画、视频或欢律弹窗 ZIP。也可以选择解压后的 `config.json`，请将 `res` 文件夹保留在同一目录。导入后可立即预览浅色和深色效果，按项或全部还原（[#32](https://github.com/TIANLI0/EncoDeck/issues/32)）。
- 可分别更换首页主图、动画、左右耳和充电盒图片。自定义素材保存在本机，刷新在线素材时会保留。
- 支持 **漫步者・花再 Free Pro** 的电量显示、降噪与环境声切换、四种音效预设和游戏模式。备齐本地控制素材后可使用专属首页面板（[#30](https://github.com/TIANLI0/EncoDeck/pull/30)）。
- 支持 **弱水时砂 ROSE Ceramics MK2** 的左右耳及充电盒电量、固件版本、三档降噪、抗风噪、通透、三种音效预设和游戏模式（[#31](https://github.com/TIANLI0/EncoDeck/pull/31)）。
- 支持 **QCY Crossky C50S** 的电量与固件版本显示、游戏模式、空间音效和三档提示音音量。耳机出盒后会隐藏无效的充电盒电量（[#34](https://github.com/TIANLI0/EncoDeck/pull/34)）。
- 在「关于」页的赞助弹窗中，可以通过 Fourthwall 使用 PayPal 或银行卡赞助开发者。支付宝和微信收款码继续保留。

---

### Added

- Under Settings → Custom artwork, import an image, animation, video or HeyMelody popup ZIP. You can also select an extracted `config.json` with its `res` folder alongside it. Preview both themes immediately and restore one item or all items for the selected headset ([#32](https://github.com/TIANLI0/EncoDeck/issues/32)).
- Customize the Home image, animation, left and right earbuds, and charging case. Your local artwork stays in place when online artwork refreshes.
- **EDIFIER Free Pro** now shows battery level and offers noise cancellation, ambient mode, four EQ presets and gaming mode. An optional Home panel is available with local control artwork ([#30](https://github.com/TIANLI0/EncoDeck/pull/30)).
- **ROSE Ceramics MK2** now shows earbud and case battery levels and firmware version. Controls include three ANC levels, wind noise reduction, transparency, three EQ presets and gaming mode ([#31](https://github.com/TIANLI0/EncoDeck/pull/31)).
- **QCY Crossky C50S** now shows battery levels and firmware version and supports gaming mode, spatial audio and three prompt volume levels. The case reading is hidden when unavailable ([#34](https://github.com/TIANLI0/EncoDeck/pull/34)).
- You can now use PayPal or a card through Fourthwall in the Sponsor menu on the About page. Alipay and WeChat Pay remain available.

## [1.19.1] - 2026-12-19 · Enco X4 降噪与首页动画 / Enco X4 noise control and Home animations

### 新增

- OPPO Enco X4 在 LE Audio（LC3）播放期间可从首页、快捷面板、托盘或快捷键切换降噪。EncoDeck 会回读实际档位，耳机拒绝时会提示。
- 实验室新增 Intel LE Audio 左右耳同步实验。可手动写入控制器特性位或恢复原值，需管理员授权。控制器重启后可能重置，改善效果仍待验证。

### 改进与修复

- 首页模型自动旋转更流畅。关闭自动旋转后可拖动或用方向键查看不同角度（[#29](https://github.com/TIANLI0/EncoDeck/issues/29)）。
- 改善耳机已连接时启动应用的弹窗显示，以及华为、OPPO 动画加载。HUAWEI FreeBuds Pro 3 可在音效页重新检测空间音频（[#25](https://github.com/TIANLI0/EncoDeck/issues/25)）。
- 小米 / Redmi 双连时优先让手机 App 控制耳机。需要电脑控制时，点「读取耳机设置」（[#26](https://github.com/TIANLI0/EncoDeck/issues/26)）。
- 改善 realme Buds Air 5 和 Sony WH-CH720N 已连接却无法读取电量或切换降噪的问题（[#27](https://github.com/TIANLI0/EncoDeck/issues/27)、[#28](https://github.com/TIANLI0/EncoDeck/issues/28)）。

---

### Added

- Change noise control on OPPO Enco X4 during LC3 playback from Home, the quick panel, the tray or hotkeys. EncoDeck reads the mode back and reports rejected changes.
- An optional Intel LE Audio sync experiment in Labs lets you apply or restore controller feature bits with admin approval. A controller restart may reset them. The effect on left/right sync remains unverified.

### Improvements and fixes

- Models rotate more smoothly on Home. Turn off auto-rotation to drag them or use the arrow keys.
- Connection popups now work more reliably at startup and while Huawei or OPPO animations load. Retry spatial audio detection for FreeBuds Pro 3 on the Sound page.
- With multipoint on, Xiaomi and Redmi earbuds give the phone app priority. Select “Read settings” to use PC controls.
- Improved access to battery levels and noise controls on realme Buds Air 5 and Sony WH-CH720N.

## [1.19.1-beta.5] - 2026-12-16 · 首页动画、连接弹窗与耳机控制 / Home animation, connection popups and headset controls

### 改进与修复

- **OPPO Enco Air5 Pro** 等机型的首页模型按屏幕刷新节奏绘制，复用位图并保留更多原图细节，减少拖动时的卡顿。在「设置 → 常规 → 首页耳机模型自动旋转」可选择「跟随系统」「开启」或「关闭」。关闭了 Windows 动画但想让耳机持续旋转时，请选「开启」（[#29](https://github.com/TIANLI0/EncoDeck/issues/29)）。
- 修复开始监听时耳机已经连上而漏掉连接弹窗的问题。华为和 OPPO 耳机的动画尚未就绪时，会短暂等待素材加载。弹窗仍遵循用户设置和冷却时间（[#25](https://github.com/TIANLI0/EncoDeck/issues/25)、[#29](https://github.com/TIANLI0/EncoDeck/issues/29)）。
- **HUAWEI FreeBuds Pro 3** 新增单独读取空间音频模式的检测方式。耳机回报有效模式后才开放原生控制。如果耳机没有回报，可在「音效」页重新检测，或打开 Windows 声音设置选用 Windows Sonic。系统空间音效和耳机原生空间音频是两项独立功能（[#25](https://github.com/TIANLI0/EncoDeck/issues/25)）。
- **REDMI Buds 8 Pro** 后台读取双连状态没有得到有效答复时，也会提前释放控制通道，减少对手机 App 的干扰。需要电脑控制时点「读取耳机设置」（[#26](https://github.com/TIANLI0/EncoDeck/issues/26)）。
- **realme Buds Air 5** 在经典蓝牙握手首次超时后就换用新连接重试，减少在无响应通道上的等待（[#27](https://github.com/TIANLI0/EncoDeck/issues/27)）。
- **Sony WH-CH720N** 优先通过 Winsock 按服务 UUID 连接，避开 Windows 返回通道号 0 导致电量、降噪等控制不可用的问题（[#28](https://github.com/TIANLI0/EncoDeck/issues/28)）。

以上机型仍需真机验证。反馈时请附上耳机固件版本、Windows 版本和诊断日志。

---

### Improvements and fixes

- **OPPO Enco Air5 Pro** and other turntables on Home now follow the display refresh cycle, reuse a bitmap and retain more source detail for smoother dragging. Under Settings → General, set model rotation to On to keep it spinning when Windows animations are off, or choose Off or the system default ([#29](https://github.com/TIANLI0/EncoDeck/issues/29)).
- Connection popups can now appear for earbuds already connected when monitoring starts. For Huawei and OPPO, the popup briefly waits for missing animation assets. Your popup preferences and cooldown still apply ([#25](https://github.com/TIANLI0/EncoDeck/issues/25), [#29](https://github.com/TIANLI0/EncoDeck/issues/29)).
- **HUAWEI FreeBuds Pro 3** can now be queried for spatial mode alone. A valid response enables native controls. Otherwise, retry detection on the Sound page or open Windows sound settings to use Windows Sonic, a separate system effect ([#25](https://github.com/TIANLI0/EncoDeck/issues/25)).
- **REDMI Buds 8 Pro** now releases control early even if a background multipoint query gets no valid response. To use PC controls, select “Read settings” ([#26](https://github.com/TIANLI0/EncoDeck/issues/26)).
- **realme Buds Air 5** now retries on a fresh Classic Bluetooth connection after the first handshake timeout ([#27](https://github.com/TIANLI0/EncoDeck/issues/27)).
- **Sony WH-CH720N** now tries Winsock by service UUID first to avoid missing battery and noise controls when Windows reports channel zero ([#28](https://github.com/TIANLI0/EncoDeck/issues/28)).

Hardware verification is pending. Please include your headset firmware, Windows version and diagnostic log with any feedback.

## [1.19.1-beta.4] - 2026-12-13 · 小米 / Redmi 双连时优先使用手机 App / Phone app priority for Xiaomi and Redmi multipoint

### 修复

- 针对 Redmi Buds 8 Pro 双连时小米耳机 App 反复显示断开的问题，EncoDeck 首次检测到双连已开启后会立即释放控制通道，并记住这副耳机的状态。之后启动或重连时不再自动打开控制通道，也不再主动维持小米 / Redmi 耳机的低功耗蓝牙连接（[#26](https://github.com/TIANLI0/EncoDeck/issues/26)）。
- 需要在电脑上操作时，在主页或快捷面板点击“读取耳机设置”。操作期间手机 App 可能短暂断开，操作结束后会立即释放通道。如果已在手机上关闭双连，手动读取一次即可恢复自动读取。此改动仍待真机验证。

---

### Fixed

- To reduce Xiaomi Earbuds app disconnects on REDMI Buds 8 Pro, EncoDeck releases control as soon as it detects multipoint and remembers the setting per device. Subsequent launches and reconnects skip automatic control connections. EncoDeck also leaves Xiaomi and Redmi Bluetooth LE links to Windows ([#26](https://github.com/TIANLI0/EncoDeck/issues/26)).
- Select “Read settings” on Home or the quick panel to use PC controls. The phone app may disconnect briefly during an operation. EncoDeck releases control immediately afterward. If you turn off multipoint on your phone, read settings once to restore automatic reads. Hardware verification is pending.

## [1.19.1-beta.3] - 2026-12-11 · Sony WH-CH720N 控制连接修复 / Sony WH-CH720N control connection fix

### 修复

- Sony WH-CH720N 已通过经典蓝牙连接，但 WinRT 无法解析 RFCOMM 控制通道时，EncoDeck 会通过 Winsock 按服务 UUID 连接，以恢复电量读取、降噪与其他耳机控制（[#28](https://github.com/TIANLI0/EncoDeck/issues/28)）。

---

### Fixed

- EncoDeck now tries Winsock with the service UUID when the Sony WH-CH720N is connected over Classic Bluetooth and WinRT cannot resolve the RFCOMM control channel. This addresses unavailable battery readings, noise control, and other headset settings ([#28](https://github.com/TIANLI0/EncoDeck/issues/28)).

## [1.19.1-beta.2] - 2026-12-05 · realme 与 Redmi 耳机连接修复 / realme and Redmi connection fixes

### 修复

- realme Buds Air 5 优先通过 Windows Winsock 连接耳机的 RFCOMM 服务，首次握手前等待 300 毫秒，以改善蓝牙已连接但耳机控制无响应的问题（[#27](https://github.com/TIANLI0/EncoDeck/issues/27)）。
- 小米 / Redmi 耳机连接后尝试读取一次状态，之后按命令或手动重试打开控制通道，空闲 500 毫秒后释放。窗口保持打开时，EncoDeck 也会把空闲的控制通道让给手机上的小米耳机 App（[#26](https://github.com/TIANLI0/EncoDeck/issues/26)）。

---

### Fixed

- realme Buds Air 5 now tries the RFCOMM service through Windows Winsock first and waits 300 ms before the first handshake. This targets a timeout where Bluetooth connects but the earbuds do not respond to control requests ([#27](https://github.com/TIANLI0/EncoDeck/issues/27)).
- EncoDeck attempts one status read after Xiaomi and Redmi earbuds connect. Further control sessions open for commands or manual retries and release the channel after 500 ms of inactivity, giving the Xiaomi Earbuds phone app room to connect even while the EncoDeck window is open ([#26](https://github.com/TIANLI0/EncoDeck/issues/26)).

## [1.19.1-beta.1] - 2026-12-02 · 小米耳机与手机 App 共存 / Xiaomi earbuds alongside the phone app

### 修复

- 小米 / Redmi：电脑和手机双连时，手机上的小米耳机 App 不再反复显示“设备已断开”。这类耳机同一时间只接受一个控制连接，EncoDeck 现在只在窗口或面板打开、或执行命令（如快捷键）时占用它，其余时间空闲几秒后就释放给手机；界面继续显示耳机最后报告的电量和设置，再次打开时自动重新连接（[#26](https://github.com/TIANLI0/EncoDeck/issues/26)）。

---

### Fixed

- Xiaomi / Redmi: with the earbuds dual-connected to the PC and a phone, the phone's Xiaomi Earbuds app no longer keeps showing them as disconnected. These earbuds take one control connection at a time; EncoDeck now holds it only while one of its windows or panels is open or a command (such as a hotkey) runs, and otherwise releases it to the phone after a few idle seconds. The last battery and settings the earbuds reported stay on show, and control reconnects by itself when EncoDeck opens again ([#26](https://github.com/TIANLI0/EncoDeck/issues/26)).

## [1.19.0] - 2026-12-01 · REDMI Buds 8 Pro 适配与升级修复 / REDMI Buds 8 Pro support and an upgrade fix

### 新增

- 小米 / Redmi：耳机报告支持时，“音效”页新增“空间音频引擎”（小米 / 杜比音效）和“空间音频场景”（标准、音乐、视频、游戏、有声书）（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

### 改进

- 降噪强度超过 10 档的耳机（如 REDMI Buds 8 Pro 的 20 档）分两行显示档位数字，不再挤成一排看不清（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：从“关闭”切回降噪或通透时，恢复耳机上次的强度，不再落到最低档（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：耳机稍后才生效的设置（如设备双连）会再确认一次，不再立即报“拒绝”；日志会记录每次写入和耳机读回的值，便于排查（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

### 修复

- 从 1.16.0 及更早版本（自带运行时）直接更新到 1.17.0 及以后、且电脑已装 .NET 10 时，旧版留下的 .NET 运行时文件不再残留在安装目录里；此前 EncoDeck 会因此无法启动，提示 “You must install or update .NET”。已出现该问题的电脑，下载并运行本版本的安装包即可恢复（[#24](https://github.com/TIANLI0/EncoDeck/issues/24)）。
- 小米 / Redmi：降噪切换到“关闭”时不再被 REDMI Buds 8 Pro 等耳机拒绝（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：查找耳机改为左右耳分别播放，REDMI Buds 8 Pro 不再没有声音（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：切换空间音频时，耳机同时调整了其他附带设置不再被误报为“拒绝”（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

---

### Added

- Xiaomi / Redmi: when the earbuds report them, the Sound page gains "Spatial audio engine" (Xiaomi / Dolby Audio) and "Spatial audio scene" (Standard, Music, Video, Game, Audiobooks) ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

### Improved

- Earbuds with more than 10 noise cancelling steps (20 on the REDMI Buds 8 Pro) show the step numbers in two rows instead of squeezing them into one unreadable row ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: switching from Off back to noise cancelling or transparency resumes the earbuds' last strength instead of the lowest step ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: a setting the earbuds apply a moment later (such as dual connection) is checked once more instead of being reported as refused at once; the log records every write and the value the earbuds read back ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

### Fixed

- Updating straight from 1.16.0 or earlier (runtimes included) to 1.17.0 or later on a PC that has .NET 10 no longer leaves the old version's .NET runtime files in the install folder; before, EncoDeck then failed to start with "You must install or update .NET". An install already affected recovers by downloading and running this version's setup ([#24](https://github.com/TIANLI0/EncoDeck/issues/24)).
- Xiaomi / Redmi: turning noise control off is no longer refused by earbuds such as the REDMI Buds 8 Pro ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: Find earbuds now rings the left and right earbud separately, so the REDMI Buds 8 Pro is no longer silent ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: switching spatial audio is no longer reported as refused when the earbuds adjust other bits of the same setting along with it ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

## [1.19.0-beta.2] - 2026-11-29 · REDMI Buds 8 Pro 降噪与双连 / REDMI Buds 8 Pro noise control and dual connection

### 改进

- 降噪强度超过 10 档的耳机（如 REDMI Buds 8 Pro 的 20 档）分两行显示档位数字，不再挤成一排看不清（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：从“关闭”切回降噪或通透时，恢复耳机上次的强度，不再落到最低档（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：耳机稍后才生效的设置（如设备双连）会再确认一次，不再立即报“拒绝”；日志会记录每次写入和耳机读回的值，便于排查（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

---

### Improved

- Earbuds with more than 10 noise cancelling steps (20 on the REDMI Buds 8 Pro) show the step numbers in two rows instead of squeezing them into one unreadable row ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: switching from Off back to noise cancelling or transparency resumes the earbuds' last strength instead of the lowest step ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: a setting the earbuds apply a moment later (such as dual connection) is checked once more instead of being reported as refused at once; the log records every write and the value the earbuds read back ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

## [1.19.0-beta.1] - 2026-11-29 · REDMI Buds 8 Pro 适配改进 / REDMI Buds 8 Pro improvements

### 新增

- 小米 / Redmi：耳机报告支持时，“音效”页新增“空间音频引擎”（小米 / 杜比音效）和“空间音频场景”（标准、音乐、视频、游戏、有声书）（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

### 修复

- 小米 / Redmi：降噪切换到“关闭”时不再被 REDMI Buds 8 Pro 等耳机拒绝（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：查找耳机改为左右耳分别播放，REDMI Buds 8 Pro 不再没有声音（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。
- 小米 / Redmi：切换空间音频时，耳机同时调整了其他附带设置不再被误报为“拒绝”（[#23](https://github.com/TIANLI0/EncoDeck/issues/23)）。

---

### Added

- Xiaomi / Redmi: when the earbuds report them, the Sound page gains "Spatial audio engine" (Xiaomi / Dolby Audio) and "Spatial audio scene" (Standard, Music, Video, Game, Audiobooks) ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

### Fixed

- Xiaomi / Redmi: turning noise control off is no longer refused by earbuds such as the REDMI Buds 8 Pro ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: Find earbuds now rings the left and right earbud separately, so the REDMI Buds 8 Pro is no longer silent ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).
- Xiaomi / Redmi: switching spatial audio is no longer reported as refused when the earbuds adjust other bits of the same setting along with it ([#23](https://github.com/TIANLI0/EncoDeck/issues/23)).

## [1.18.0] - 2026-11-26 · 设置重新分类与分段式降噪控件 / Settings regrouped and segmented noise controls

### 新增

- 新增“连接”页：设备双连（已配对设备、优先设备）、Swift Pair 快速配对和 2.4G 勿扰集中在这里（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。

### 改进

- 各品牌耳机的设置按用途分到“音效”“控制”等页面的卡片中，取代原来的“更多设置”；耳机没有的设置整张卡片隐藏（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 降噪档位和子模式改为分段按钮，切换立即生效并平滑过渡；只有耳机迟迟未确认时才显示转圈（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 各品牌设置写入期间控件暂时停用，失败时只恢复这一项并显示原因。
- 应用内更新在运行安装程序前校验哈希和数字签名；BlueCaster 连接和 LHDC 部署增加安全校验。
- 空闲或窗口不可见时减少后台轮询和界面刷新；日志文件限制大小并保留最近 7 天。
- EDIFIER W830NB 经 BlueCaster 以 LHDC 连接时无法切换空间音效，提示会说明原因（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。
- 实验室的 LE Audio 码率改进了自动恢复方式，之前应用过的请重新点一次“应用”。

### 修复

- 拖动滑块后立即切换页面或退出，改动不再丢失。
- 蓝牙驱动重置或适配器重新插拔后，设备列表会自动恢复。
- 连接过程中耳机断开时，状态不再长时间停在“重连中”。
- 其他若干稳定性问题。

---

### Added

- A new Connections page brings together dual connection (paired devices, preferred device), Swift Pair and 2.4 GHz do not disturb ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).

### Improved

- Every brand's settings are sorted by purpose into cards on the Sound, Controls and other pages, replacing the old "More settings" list; cards for settings the earbuds don't have are hidden ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- Noise levels and sub-modes are now segmented buttons that apply at once with smooth transitions; a spinner appears only when the earbuds are slow to confirm ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- While a setting is being written its control is disabled; if the write fails, only that setting is restored and the reason is shown.
- In-app updates check the hash and digital signature before running the installer; the BlueCaster connection and LHDC deployment gained security checks.
- Less background polling and rendering when idle or when the window is hidden; log files are size-limited and kept for 7 days.
- When EDIFIER W830NB refuses spatial sound over LHDC through BlueCaster, the message explains why ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).
- The Labs LE Audio bitrate restores your choice in a new way; if you had applied one, press Apply once more.

### Fixed

- Slider changes are no longer lost when you switch pages or quit right after dragging.
- The device list recovers on its own after a Bluetooth driver reset or adapter re-plug.
- If the earbuds disconnect while connecting, the status no longer stays on "Reconnecting" for long.
- Various other reliability fixes.

## [1.18.0-beta.3] - 2026-11-24 · 安全加固与稳定性 / Hardening and reliability

### 改进

- 实验室的 LE Audio 码率：自动恢复用的计划任务不再运行 EncoDeck 本身，只运行系统自带的 `rundll32` 和 `%ProgramData%\EncoDeck\LeHook\` 里的组件副本；该文件夹改为只有管理员可以改动。已经应用过的选择请重新点一次“应用”以换成新的任务。Windows 更新改动了 LE Audio 相关代码后，自动恢复会失败，同样需要重新“应用”。
- 应用内更新：发布页没有提供 SHA-256 时不再下载；运行安装程序前会重新校验文件并检查数字签名，签名者须与当前安装的 EncoDeck 一致。
- 连接 BlueCaster 时确认对方属于当前用户、管理员或系统，并且不再允许它以你的身份操作。
- LHDC：每次以管理员权限部署前，按组件自带的清单校验所有文件；运行时被改动时拒绝部署，需重新安装组件。
- 漫步者、vivo、小米、索尼、Nothing、Google、Bose、三星、森海塞尔、荣耀、EarFun、水月雨、AKG 等品牌：设置写入期间对应控件会暂时停用，失败时只恢复这一项原来的值并显示原因。
- 没有可关注的设备时，后台不再定时检查编码和驱动状态；主窗口最小化或不可见时，首页的耳机模型停止刷新，3D 模型自动旋转的刷新降到约 30 帧。
- 设置页的滑块停手后才保存一次；改动无关设置时不再重新注册全局快捷键、重建耳机选项。
- 日志文件单个上限 20 MB，超出后续写到新文件，保留最近 7 天；后台线程出错导致退出时会留下日志。

### 修复

- 拖动 EQ、低音、提示音量等滑块后立刻切换页面、关闭窗口或退出，改动不再丢失。
- OPPO：切换内置 EQ 预设失败后，之前选中的自定义 EQ 不再显示为未选中。
- 蓝牙驱动重置、适配器重新插拔或被其他程序接管后，设备列表不再停住，会自动恢复。
- 连接控制通道的过程中耳机断开，状态不再停在“重连中”最长 30 秒；此时点“重试”也会立即生效。
- 其他品牌耳机每收到一条数据就刷新一次界面和缓存的问题。
- 头戴式耳机的低电量通知不再写成“左耳”。
- 开启左右声道校准后长时间播放时，系统音频对象不再堆积。
- 日志文件一次写入失败后，本次运行不再停止记录。
- BlueCaster 断开的瞬间发出的操作不再报内部错误。

---

### Improved

- Labs LE Audio bitrate: the scheduled task that restores your choice no longer runs EncoDeck itself, only Windows' own `rundll32` with the component copy in `%ProgramData%\EncoDeck\LeHook\`, a folder that only administrators can now change. If you had applied a choice, press Apply once more to switch to the new task. After a Windows update that changes the LE Audio code the automatic restore fails and Apply is needed again as well.
- In-app updates: nothing is downloaded when the release publishes no SHA-256; before the installer runs, the file is checked again and its digital signature must come from the same publisher as the installed EncoDeck.
- When connecting to BlueCaster, EncoDeck checks that it belongs to you, an administrator or the system, and no longer lets it act on your behalf.
- LHDC: before every deployment with administrator rights, all files are checked against the list the component ships; an altered runtime is refused and has to be installed again.
- EDIFIER, vivo, Xiaomi, Sony, Nothing, Google, Bose, Samsung, Sennheiser, HONOR, EarFun, MOONDROP, AKG and others: a control is disabled while its setting is being written, and a failed write restores only that setting and says why.
- With no device to watch, the background checks of the codec and driver state stop; while the main window is minimized or hidden the earbud model on the home page stops refreshing, and the 3D model's idle rotation is drawn at about 30 frames per second.
- Sliders on the Settings page save once after you stop; changing an unrelated setting no longer re-registers global hotkeys or rebuilds the earbud options.
- A log file is capped at 20 MB and continues in a new file, with the last 7 days kept; a crash on a background thread now leaves a log entry.

### Fixed

- Dragging the EQ, bass or prompt volume slider and immediately switching pages, closing the window or exiting no longer loses the change.
- OPPO: after a built-in EQ preset fails to apply, the custom EQ you had selected no longer shows as deselected.
- After a Bluetooth driver reset, an adapter being unplugged and plugged back in, or another program taking the adapter, the device list no longer freezes and recovers by itself.
- When the earbuds drop while the control channel is being opened, the status no longer stays on "Reconnecting" for up to 30 seconds; Retry now takes effect at once too.
- Other brands' earbuds refreshed the interface and the cache for every piece of data received.
- The low-battery notification for headphones no longer says "Left".
- System audio objects no longer pile up during long playback with left/right calibration on.
- File logging no longer stops for the rest of the session after a single failed write.
- An action sent at the moment BlueCaster disconnects no longer reports an internal error.

## [1.18.0-beta.2] - 2026-11-23 · 设置重新分类与新的“连接”页 / Settings regrouped and a new Connections page

### 新增

- 新增“连接”页：设备双连（已配对设备列表、优先设备）从“控制”页移到这里，另有“连接设置”卡片放 Swift Pair 快速配对和 2.4G 勿扰（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。

### 改进

- 各品牌耳机的设置按用途分到所在页面的卡片中，取代原来的“更多设置”（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）：
  - “音效”页新增“聆听”（场景模式、环绕、智能音量调节）和“音质”（Hi-Res、LDAC、aptX Adaptive / Lossless、LC3、DSEE、左右声道互换、增益）。
  - “控制”页依次为耳机控制（手势之后是触控操作 / 触控锁、按键分配、快捷语音指令）、游戏模式、“佩戴与通话”（佩戴检测、入睡暂停音乐播放、Speak-to-Chat、自动接听、通话麦克风）、点头摇头控制、贴合度检测、查找耳机和“通用”（提示音与音量、指示灯、自动关机）。
  - Sony 的环境声级别移到首页降噪卡片中。
  - 耳机没有的设置整张卡片隐藏；某页没有任何可用设置时显示说明，不再出现只有标题的空卡片。
- 分段按钮和底槽改用 Windows 控件的标准圆角，不再是圆润的胶囊形（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 切换降噪模式、档位或子模式后，只有耳机超过约 0.7 秒仍未确认时才显示转圈，正常切换不再每次闪一下；降噪标题旁重复的转圈已去掉（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- EDIFIER W830NB 经 BlueCaster 以 LHDC 连接时拒绝切换到空间音效，提示现在说明原因，并建议在 BlueCaster 中改用 SBC（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。

---

### Added

- A new Connections page: dual connection (the paired-device list and the preferred device) moves here from the Controls page, with a Connection settings card for Swift Pair and 2.4 GHz do not disturb ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).

### Improved

- Every brand's settings are sorted by purpose into cards on the page they belong to, replacing the old "More settings" list ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)):
  - The Sound page gains Listening (scene, surround, smart volume) and Audio quality (Hi-Res, LDAC, aptX Adaptive / Lossless, LC3, DSEE, swap left / right channels, gain).
  - The Controls page shows earbud controls (gestures, then touch controls / touch lock, button assignments and voice commands), game mode, Wear and calls (in-ear detection, pause when asleep, Speak-to-Chat, auto-answer calls, call microphone), head nodding/shaking control, the earbud fit test, find my earbuds and General (alert sound and its volume, indicator light, auto power off).
  - Sony's ambient sound level moves into the noise control card on the home page.
  - Cards for settings the earbuds don't have are hidden; a page with nothing to set says so instead of showing an empty card.
- Segmented buttons and their track use the standard Windows control corner radius instead of a rounded pill ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- After changing the noise mode, level or sub-mode, a spinner appears only if the earbuds take longer than about 0.7 s to confirm, so normal changes no longer flash one; the duplicate spinner by the noise control title is gone ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- When EDIFIER W830NB refuses spatial sound over LHDC through BlueCaster, the message now says why and suggests switching to SBC in BlueCaster ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).

## [1.18.0-beta.1] - 2026-11-20 · 分段式降噪控件 / Segmented noise controls

### 改进

- 降噪档位、子模式（如 EarFun 的降噪子模式和手动档位）改为分段按钮：同一组选项放在一条底槽里，选中标记会滑到新选项（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 切换降噪模式、档位或子模式时立即显示新选择，并转圈直到耳机确认；耳机未采用时回到它实际所处的选项。
- 切换降噪模式时，下面的档位和子模式行立即换成新模式的（显示上次在该模式下的选择），出现和收起时平滑过渡，卡片高度不再跳动。

---

### Improved

- Noise levels and sub-modes (such as EarFun's noise cancelling sub-modes and manual levels) are now segmented buttons: the options share one track and the selection slides to the new one ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- Changing the noise mode, level or sub-mode shows the new choice at once, with a spinner until the earbuds confirm it; if they keep another setting, the selection returns to it.
- When the noise mode changes, the level and sub-mode rows below switch to the new mode's at once (showing the choice last used in it), and they appear and disappear smoothly instead of making the card jump.

## [1.17.0] - 2026-11-19 · BlueCaster 连接控制与精简安装 / BlueCaster connection control and a compact install

### 新增

- 经 BlueCaster 连接的耳机也可以在快捷面板、首页和“设备”页“断开此电脑”（停止 BlueCaster 到耳机的推流，EncoDeck 随后不再控制它）和“连接此电脑”（启动 BlueCaster 中这副耳机的连接配置，后台未运行时先启动后台）。只在 BlueCaster 中配对过、上次经 BlueCaster 连接，或 Windows 已没有蓝牙适配器（BlueCaster 接管了电脑自带的那一个）的耳机，连接走 BlueCaster（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 安装包会按电脑自动选择版本：已装有 .NET 10 运行时和 Windows App Runtime 2.5.1 及以上的电脑安装共享运行时的精简版（安装后约 50 MB，原来约 185 MB），其他电脑仍安装自带运行时的版本，不会额外安装任何东西。每次安装和应用内更新都会重新选择。

### 改进

- 界面中的“A2DP Bridge”统一改称 BlueCaster（实验室卡片、首页和快捷面板徽标、提示文字）。
- BlueCaster 卡片和说明不再假定必须使用“独立 USB 适配器”：BlueCaster 也可以接管许多笔记本自带的蓝牙适配器（此时 Windows 自己没有蓝牙）。
- BlueCaster 卡片的编码列表按 BlueCaster 3.0 更新：补上 aptX Adaptive、FastStream，aptX HD、aptX LL、Opus 改为正式支持；Opus 05 与 LC3（LE Audio）标为仅开发者模式（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- LE Audio 左右声道校准：有其他声音（如音乐、视频）在播放时也能重新建立链路。EncoDeck 会暂时停掉静音流再恢复，播放中的声音会短暂中断；只有正在播放的本身就是游戏音频时才等它停止。

### 修复

- LE Audio 码率与延迟：网络较慢时，下载所需的调试符号不再因总耗时过长而失败，只在长时间没有数据时才超时；再次尝试时从已下载的部分继续。

---

### Added

- Earbuds connected through BlueCaster can now be disconnected from this PC in the tray panel, on the home page and on the Devices page (this stops BlueCaster's stream to them, and EncoDeck stops controlling them), and connected again (this starts BlueCaster's connection profile for them, starting its background process first if needed). Connecting goes through BlueCaster for earbuds paired only in BlueCaster, last connected through it, or when Windows has no Bluetooth adapter left because BlueCaster took over the built-in one ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- The installer picks the build for the PC: where the .NET 10 runtime and the Windows App Runtime 2.5.1 or later are already installed, it installs the compact shared-runtime build (about 50 MB installed instead of about 185 MB); elsewhere it installs the build with the runtimes included, and never installs anything extra. The choice is made again on every install and in-app update.

### Improved

- "A2DP Bridge" is now called BlueCaster throughout the app (Labs card, home page and tray panel badge, messages).
- The BlueCaster card and guide no longer assume a dedicated USB adapter: BlueCaster can also take over the adapter built into many laptops (Windows then has no Bluetooth of its own).
- The BlueCaster card lists the codecs of BlueCaster 3.0: aptX Adaptive and FastStream were added, aptX HD, aptX LL and Opus are no longer marked experimental, and Opus 05 and LC3 (LE Audio) are marked developer-mode only ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- LE Audio left/right calibration: the link can now be rebuilt while other sound (music, video) plays. EncoDeck briefly drops the silence and brings it back, so what plays cuts out for a moment; it only waits when what plays is game audio itself.

### Fixed

- LE Audio bitrate and latency: on a slow connection, downloading the debug symbols it needs no longer fails for taking too long; it only times out when no data arrives for a while, and the next attempt resumes the part already downloaded.

---

## [1.16.0] - 2026-11-18 · 荣耀亲选 X5s Pro / HONOR CHOICE Earbuds X5s Pro

### 新增

- HONOR CHOICE Earbuds X5s Pro（`USFY`，Wingcloud 方案）支持电量、降噪（智能 / 轻度 / 中度 / 深度）、通透、预设 EQ、LDAC 开关、空间环绕声开关、长按降噪循环、左右耳双击 / 三击手势和固件信息。协议依据独立安卓项目 [my-x5s-pro](https://github.com/shui-tiao/my-x5s-pro)，已在真机（固件 1.1.64.2）逐项验证。
- 切换 LDAC 时耳机会重启蓝牙：EncoDeck 直接采信写入值，连接自行恢复后不再提示“耳机没有响应”，残留的提示也会自动消失。

### Added

- Added support for the HONOR CHOICE Earbuds X5s Pro (`USFY`, Wingcloud): battery, noise cancelling (dynamic / cozy / general / ultra), transparency, EQ presets, LDAC and surround sound switches, the squeeze-and-hold noise cycle, double / triple squeeze gestures and firmware information. Protocol facts come from the independent Android project [my-x5s-pro](https://github.com/shui-tiao/my-x5s-pro) and were verified on hardware (firmware 1.1.64.2).
- Switching LDAC restarts the earbuds' Bluetooth: EncoDeck trusts the write and reconnects on its own instead of reporting "The earbuds didn't respond", and clears that stale message.

---

## [1.15.2] - 2026-11-18 · 已签名的安装包，W830NB 与 BlueCaster 修复 / Signed installer, W830NB and BlueCaster fixes

### 修复

- EDIFIER W830NB：切换降噪模式和音效时也会等耳机的提示音播完再发送下一次设置，连续切换不再失败；同时修改的几项设置依次发送，没有应答时自动重发一次（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。
- 在 EncoDeck 里断开的耳机由 BlueCaster 播放时，EncoDeck 会通过 BlueCaster 接管控制（降噪、音效等），播放停止后回到“已在 EncoDeck 中断开”；不会改动 Windows 的蓝牙连接（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。

### 改进

- 安装包、卸载程序和 EncoDeck 自己的程序文件带有 Authenticode 数字签名和时间戳，Windows 不再显示“未知发布者”。
- 安装程序的第一页和安装完成页提供“发行说明”和“帮助与支持”链接，许可条款改为在第一页内联确认，安装少一步；“应用和功能”里也能找到这两个链接。
- 卸载时一并清理 LE Audio 设置留下的系统级数据。

---

### Fixed

- EDIFIER W830NB: changing the noise mode or the sound effect also waits for the headphones' voice prompt before the next setting, so switching several times in a row no longer fails; settings changed together are sent one after another, and an unanswered one is sent once more ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).
- Headphones disconnected in EncoDeck that play through BlueCaster are now controlled through BlueCaster (noise mode, sound effects, …) while it plays, and return to "Disconnected in EncoDeck" when it stops; the Windows Bluetooth connection is left alone ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).

### Improved

- The installer, the uninstaller and EncoDeck's own program files carry an Authenticode signature with a timestamp, so Windows no longer shows "Unknown publisher".
- The installer's first and last pages link to the release notes and to help and support, and the license is accepted inline on the first page, one step less; Settings > Apps shows both links too.
- Uninstalling also removes the system-wide data left by the LE Audio settings.

## [1.15.1] - 2026-11-13 · 漫步者 W830NB 场景模式修复与新安装程序 / W830NB scene fixes and a new installer

### 修复

- EDIFIER W830NB：连续切换场景模式不再失败。耳机每次切换后会播约 2 秒提示音，期间不理会新的设置；现在 EncoDeck 会等提示音播完再发送下一次切换（用耳机按键切换后也一样），偶尔没有应答时自动重发一次，不再提示“耳机没有响应，设置未改变”（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。
- EDIFIER W830NB：耳机拒绝切换到某个场景模式时（例如通过 BlueCaster 使用时切换空间音效），如实提示“耳机没有切换到这个场景模式”并说明原因，不再误报为没有响应（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。
- 从 1.15.0 及更早版本（Inno Setup 安装包）覆盖安装或应用内更新到本版本时，沿用原来的安装位置（当前用户或所有用户）、桌面快捷方式和“开机自启”设置，设置与设备数据不受影响；旧版的卸载程序（`unins000.exe`）在更新时一并清理，“应用和功能”里只保留一个 EncoDeck。

### 改进

- 安装程序改用 [FluentSetup](https://github.com/TIANLI0/FluentSetup) 制作，界面与 Windows 11 一致；安装中途出错或取消时自动还原，不留下半装的文件。
- 应用内更新时显示安装进度窗口，完成后自动重新打开 EncoDeck；为所有用户安装的副本会先请求管理员权限。
- 卸载时只弹出一次管理员权限确认（以前最多三次），即可撤销 EncoDeck 用管理员权限做过的改动（编解码日志、蓝牙服务权限、LE Audio 恢复任务）。

---

### Fixed

- EDIFIER W830NB: switching scenes several times in a row no longer fails. The headphones announce each new scene with a voice prompt of about two seconds and ignore settings meanwhile; EncoDeck now waits for the prompt before the next switch (also after a switch with the headphones' button) and sends an unanswered switch once more, instead of reporting "The earbuds didn't respond" ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).
- EDIFIER W830NB: when the headphones refuse a scene (for example spatial audio while they are used through BlueCaster), EncoDeck says so and why, instead of reporting that they did not respond ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).
- Installing over 1.15.0 or earlier (Inno Setup installers), or updating from the app, keeps the install location (current user or all users), the desktop shortcut and the "Start with Windows" setting; settings and device data are untouched. The old uninstaller (`unins000.exe`) is removed during the update, so Apps & features lists EncoDeck once.

### Improved

- The installer is now built with [FluentSetup](https://github.com/TIANLI0/FluentSetup): a Windows 11 style setup that rolls everything back if it fails or is cancelled.
- In-app updates show the setup's progress window and open EncoDeck again when done; a copy installed for all users asks for administrator permission first.
- Uninstalling asks for administrator permission once (previously up to three times) to undo what EncoDeck changed with administrator rights (codec log, Bluetooth service access, LE Audio restore task).

## [1.15.0] - 2026-11-12 · 多品牌适配与连接控制 / Multi-brand support and connection control

### 新增

- 耳机面板、首页和设备页支持连接 / 断开这台电脑；断开后 EncoDeck 不再自动重连，重启后仍保持，便于其他应用使用耳机。关闭双连时切换到其他设备后，这台电脑不会把耳机连回（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- EDIFIER W830NB 支持电量、深度 / 舒适 / 宽频 / 防风降噪、关闭、环境声（通透）−3～+3 档和四种预设音效；主页补齐通透档位入口。音乐 / 游戏 / 空间音效场景切换不再需要开启实验功能，每次切换仍回读确认；耳机按键切换后同步更新界面（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。
- 耳机面板和首页可直接切换 EarFun 的降噪 / 通透子模式；Air Pro 4+ / 5 和 Wave Pro X 的降噪分为耳道智能自适应 / 自适应 / 手动 / 抗风噪，手动模式下可选 1–4 档（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。

### 改进

- A2DP Bridge 组件适配更名后的 BlueCaster 3.x，内置版本为 3.0.0-beta.3；兼容已有 A2DPWB 2.x 安装，组件更新不再限定 2.x，可从实验室更新并由 BlueCaster 自动迁移配对和设置。
- LE Audio 左右声道校准保持的静音流改为“游戏”类音频流，避免游戏开始或停止发声时因流模式切换而重建链路。更新后请重新检查左右对齐；“传输方式”为“自动”时会持续使用低延迟参数，需要稳定对齐请固定为“抗干扰优先”。
- 界面图标改用 Fluent UI System Icons；耳机面板右上角提供连接 / 断开按钮，点击耳机图片或名称打开主界面；未连接时电量淡化，低电量时标红。
- Probe 的 `watch` 按型号选择控制服务和协议，支持 W830NB 等非 OPPO 设备逐帧记录控制数据；仅支持 OPPO 的命令不会向其他品牌发送数据。

### 修复

- 华为空间音频状态回读后，音效页提供关闭 / 固定 / 头部跟踪切换；主页入口与设置卡片共用判断，避免点入空页。未能确认的模式在本次连接内隐藏（[#19](https://github.com/TIANLI0/EncoDeck/issues/19)）。
- 托盘右键菜单只显示耳机支持的降噪模式；不支持降噪时隐藏整个子菜单。
- 修复 Probe `watch` 对 W830NB 报 `ServiceNotFound`、LHDC 组件接管 A2DP 时的编码显示及首页顶部多余空白；LE Audio 校准在耳机刚连接时继续重试。

### 移除

- 移除实验室中仅 Enco X4 可用的“Intel 左右同步调度”开关。

---

### Added

- Connect or disconnect this PC from the tray panel, Home and Devices. After disconnecting, EncoDeck leaves the headphones alone, including after an app restart. Switching to another host with multipoint disabled no longer pulls the headphones back to this PC ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- EDIFIER W830NB battery, Deep / Comfort / Broadband / Wind noise cancellation, Off, ambient sound (transparency) levels −3 to +3 and four EQ presets. Home now exposes ambient levels. Music / Game / Spatial sound scenes no longer require experimental features; every write is checked by read-back, and headset button changes update the interface ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).
- EarFun ANC and ambient sub-modes on Home and the tray panel. Air Pro 4+ / 5 and Wave Pro X offer Ear adaptive / Adaptive / Manual / Wind reduction, with levels 1–4 under Manual ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).

### Improved

- Support BlueCaster 3.x, the renamed A2DP Windows Bridge, with built-in version 3.0.0-beta.3. Existing A2DPWB 2.x installations are recognized, updates are no longer limited to 2.x, and BlueCaster migrates pairings and settings on first start.
- LE Audio left/right calibration holds a game audio stream to avoid link rebuilds when games start or stop playing. Check alignment again after updating. Automatic transport keeps low-latency parameters; choose reliability first for stable alignment.
- Fluent UI System Icons, a connect/disconnect button in the tray panel, clickable headphone image/name to open the main window, faded disconnected battery indicators and red low-battery indicators.
- Probe `watch` selects the model's control service and protocol and traces frames for non-OPPO devices including W830NB. OPPO-only commands do not send data to other brands.

### Fixed

- HUAWEI spatial audio settings appear after a valid device report, offering Off / Fixed / Head tracking with read-back confirmation. Home and Sound share the availability check, preventing empty destinations; unconfirmed modes are hidden for the current connection ([#19](https://github.com/TIANLI0/EncoDeck/issues/19)).
- The tray menu offers only supported noise modes and hides the submenu when noise control is unavailable.
- W830NB Probe `watch` ServiceNotFound errors, codec display while the LHDC component handles A2DP, extra space at the top of Home, and calibration retries immediately after connection.

### Removed

- The Enco X4-only Intel left/right sync schedule switch in Labs.

## [1.15.0-beta.3] - 2026-11-09 · BlueCaster 适配与 W830NB 降噪 / BlueCaster support and W830NB noise control

### 新增

- EDIFIER W830NB 支持降噪：深度 / 舒适 / 宽频 / 防风 / 关闭，环境声可选 −3～+3 档；支持预设音效（经典 / 流行 / 古典 / 摇滚）；场景模式（音乐 / 游戏 / 空间音效）作为实验功能放在控制页，每次切换都回读确认。用耳机按键切换后，界面随耳机上报同步更新（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。

### 改进

- 实验室的 A2DP Bridge 组件适配 [BlueCaster](https://github.com/SeiyaFunaokaJP/BlueCaster)（A2DP Windows Bridge 3.0 起更名）：内置版本更新为 3.0.0-beta.3，组件更新不再限定 2.x，会取官方最新版本（含测试版，不含只推送给主动开启用户的 alpha 版本）。EncoDeck 同时识别 BlueCaster 与仍在使用的 A2DPWB 2.0.x：新旧程序、安装位置、开机启动项、后台管道与互斥体、驱动记录文件夹都能找到，已有的组件可直接在实验室更新，配对和设置由 BlueCaster 首次启动时自动迁移。

---

### Added

- EDIFIER W830NB noise control: Deep / Comfort / Broadband / Wind / Off, with ambient sound levels −3 to +3; EQ presets (Classic / Pop / Classical / Rock); scene modes (Music / Game / Spatial sound) as an experimental feature on the Controls page, each change confirmed by read-back. Changes made with the earbuds' buttons show up as the earbuds report them ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).

### Improved

- The Labs page's A2DP Bridge component supports [BlueCaster](https://github.com/SeiyaFunaokaJP/BlueCaster), the new name of A2DP Windows Bridge from 3.0: the built-in version is now 3.0.0-beta.3, and component updates are no longer limited to 2.x but take the newest official build (betas included, not the alphas upstream offers only on request). EncoDeck recognizes both BlueCaster and an A2DPWB 2.0.x still in use: old and new programs, install locations, startup entries, background pipe and mutex, and driver record folders are all found; an existing component updates from the Labs page, and BlueCaster moves its pairings and settings over at its first start.

## [1.15.0-beta.2] - 2026-11-06 · 华为空间音频与 EarFun 降噪档位 / HUAWEI spatial audio and EarFun noise cancelling levels

### 改进

- EarFun Air Pro 4+ / 5 和 Wave Pro X 的降噪子模式改为“耳道智能自适应 / 自适应 / 手动 / 抗风噪”，选“手动”后在下方选 1–4 档（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- Probe 的 `watch` 支持 EDIFIER W830NB 等非 OPPO 耳机：按型号选择控制通道，并逐帧打印收发的控制数据，便于记录降噪等状态变化；只支持 OPPO 协议的命令遇到其他品牌时直接拒绝，不发送任何数据（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。

### 修复

- 华为耳机的音效页现在显示空间音频卡片：耳机回读到空间音频状态后，可切换“关闭 / 固定 / 头部跟踪”，每次切换都以回读确认；某个模式未被确认时，本次连接内隐藏该模式，其余模式照常可用。主页“空间音频”一行和音效页卡片使用同一判断，不再点进去是空页（[#19](https://github.com/TIANLI0/EncoDeck/issues/19)）。
- 托盘右键菜单的“降噪模式”只列出耳机支持的模式；不支持降噪的耳机不再显示该菜单（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- Probe 的 `watch` 不再对 EDIFIER W830NB 报 `ServiceNotFound`（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。

---

### Improved

- EarFun Air Pro 4+ / 5 and Wave Pro X noise cancelling sub-modes are now Ear adaptive / Adaptive / Manual / Wind reduction; with Manual selected, pick level 1–4 below it ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- Probe `watch` works with non-OPPO earbuds such as the EDIFIER W830NB: it picks the control channel by model and prints every control frame sent and received, so state changes like noise control can be recorded. OPPO-only commands refuse other brands without sending anything ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).

### Fixed

- HUAWEI earbuds now show the spatial audio card on the Sound page: once the earbuds report a spatial audio state, Off / Fixed / Head tracking can be switched, each change confirmed by read-back. A mode the earbuds do not confirm is hidden for the rest of the connection while the others stay available. The Home page's spatial audio row and the Sound page card use the same check, so the row never opens an empty page ([#19](https://github.com/TIANLI0/EncoDeck/issues/19)).
- The tray menu's Noise control lists only the modes the earbuds support, and is hidden for earbuds without noise control ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- Probe `watch` no longer fails with `ServiceNotFound` on the EDIFIER W830NB ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).

## [1.15.0-beta.1] - 2026-11-05 · 连接与断开 / Connect and disconnect

### 新增

- 耳机面板、首页和设备页可以连接 / 断开这台电脑；断开后 EncoDeck 不再自动重连，便于其他应用使用耳机（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 设备双连关闭时，从设备管理连接其他设备后，这台电脑随之断开，不会被连回；“本机”也可直接断开。
- 耳机面板和首页可切换 EarFun 的降噪 / 通透子模式（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）。
- 支持 EDIFIER W830NB 的电量显示（[#18](https://github.com/TIANLI0/EncoDeck/issues/18)）。

### 改进

- 图标改用 Fluent UI System Icons。
- 耳机面板右上角改为连接 / 断开按钮，点耳机图片或名称打开主界面。
- 未连接时电量变淡，低电量时显示为红色。
- A2DP Bridge 组件改从官方 Release 下载，并可更新到最新的 2.x 版本（含测试版）。

### 修复

- LHDC 组件接管 A2DP 时，正确显示 LHDC V5 和码率。
- 首页顶部不再留出大片空白。
- LE Audio 左右声道校准在耳机刚连接时会继续重试。

### 移除

- 实验室中仅 Enco X4 可用的“Intel 左右同步调度”开关。

---

### Added

- Connect or disconnect this PC from the tray panel, the Home page and the Devices page; after disconnecting, EncoDeck no longer reconnects the earbuds, so other apps can use them ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- With dual connection off, connecting another device from Device management disconnects this PC without it being pulled back; "This PC" can also be disconnected directly.
- EarFun noise cancelling and ambient sub-modes in the tray panel and on the Home page ([#16](https://github.com/TIANLI0/EncoDeck/issues/16)).
- Battery levels for the EDIFIER W830NB ([#18](https://github.com/TIANLI0/EncoDeck/issues/18)).

### Improved

- Icons now come from Fluent UI System Icons.
- The tray panel's top right is now a connect / disconnect button; click the earbuds' picture or name to open the main window.
- Battery levels fade while disconnected and turn red when low.
- The A2DP Bridge component downloads from the official releases and updates to the newest 2.x build (betas included).

### Fixed

- LHDC V5 and its bitrate are shown correctly while the LHDC component handles A2DP.
- No more large empty space at the top of the Home page.
- LE Audio left/right calibration keeps retrying right after the earbuds connect.

### Removed

- The "Intel left/right sync schedule" switch in Labs (Enco X4 only).

## [1.14.0] - 2026-11-02 · LC3 一键切换与 EarFun 支持

### 新增

- Enco X4 / X3 可在 LC3（LE Audio）和传统蓝牙之间一键切换，不删除配对、不需要配对模式（实验室 LE Audio 卡片或耳机面板的“音频连接”）。首次需要管理员授权一次。
- 支持 EarFun Air Pro 4+ 等 23 款 EarFun / ATVEL 耳机（[#16](https://github.com/TIANLI0/EncoDeck/issues/16)）：降噪、游戏模式、双设备与已配对设备列表、入耳检测、提示音量、查找、触控手势与触控锁、通话麦克风、LDAC / aptX 开关、EQ 与预设、恢复出厂。EarFun 的 EQ 无法读回，显示的是 EncoDeck 上次发送的曲线。
- 设备页新增“设备信息”，显示固件版本和产品 ID。
- 实验室新增（实验性）：
  - LE Audio 左右声道校准：解决部分 Intel 蓝牙电脑上左耳晚一帧、声音偏右的问题。
  - LE Audio 码率与延迟：可选 LC3 档位和传输方式，重启后自动恢复；Enco X4 可开启 Intel 左右同步调度，播放中不再漂移到左右错位。
  - 不切换到通话模式：游戏语音不再把耳机切到低音质的通话配置（同时禁用耳机麦克风）。
  - 从 Windows 读取音频编码：首页显示 Windows 实际使用的 A2DP 编码（如 AAC、LDAC、LHDC）。

### 改进

- 首页和耳机面板按 Windows 实际使用的输出显示 LC3 或 A2DP，不再显示耳机自报的编码。

### 修复

- Enco X4 / X3 的 LE Audio 反复掉线、断开后连不回来、游戏中左右声道突然不同步。
- Enco X4 / X3 在 EncoDeck 重启、升级或电脑唤醒后既没有 LC3 也没有声音；退出时 Windows 的 LC3 输出不再卡死。
- 切换 LC3 / 传统蓝牙后，耳机输出成为默认播放设备，不再残留旧的“耳机”输出。

### 移除

- 实验室 LE Audio 卡片的“禁用耳机麦克风”，已并入“不切换到通话模式”。

## [1.13.0] - 2026-10-30 · realme 降噪与 EQ

### 新增

- realme Buds T500 Pro 支持切换降噪模式（关闭、通透、降噪，以及智能 / 深度 / 中度 / 轻度档位）和四种预设 EQ（[#14](https://github.com/TIANLI0/EncoDeck/issues/14)）。其他已有用户确认的 realme 型号（Buds Air6 / Air7 / Air8 系列、T200、T300、T310 等）同样提供降噪与预设 EQ，尚未确认的型号暂列为实验功能。写入前检查耳机上报的能力，写入后读回确认。协议参考 [QuickBuds](https://github.com/spizganed/QuickBuds) 与 Gadgetbridge。

### 改进

- LE Audio（LC3）连接时只在 Enco X4 上将降噪控件置灰：X4 实测在 LE Audio 下不接受来自电脑的降噪切换，其他耳机（包括小米 / Redmi 等其他品牌）照常可以切换降噪；实验室页的相关提示也只在 X4 上显示。
- AKG N5 / N9 Hybrid 的实验性降噪改为按 Airoha RACE 规范解析降噪状态，并按芯片型号选择环境声档位；开启实验性功能后可切换关闭、降噪与环境声，写入前先读取、写入后回读确认。耳机未应答或应答无法识别时，设备能力列表会说明降噪不可用的原因，不再只显示电量。开启“原始协议日志”后记录 AKG 的收发帧。感谢 kalicyh/Raito 与 HellzYeahh/earshot 的公开研究。

### 修复

- 修复 REDMI Buds 8 Pro 等小米耳机在 LE Audio 下重连后控制通道一直停在“正在连接”、需在 Windows 中删除并重新配对的问题（[#15](https://github.com/TIANLI0/EncoDeck/issues/15)）：控制写入在耳机支持时改用无响应写入；写入卡住时，下次先尝试另一只耳机的 LE 连接和经典蓝牙控制通道。诊断日志新增所用连接、写入方式和重试间隔。

## [1.12.0] - 2026-10-29 · 经 A2DP Bridge 控制耳机与日语界面

### 新增

- 新增日语界面：设置 › 语言可选择“日本語”，跟随系统时日语 Windows 自动使用日语；安装程序也提供日语。
- 耳机只经 A2DP Bridge 连接时也能控制（[#9](https://github.com/TIANLI0/EncoDeck/issues/9)）：配合 A2DP Windows Bridge 2.0.2-beta.10 及以上版本，EncoDeck 通过 Bridge 自己的适配器打开耳机的控制通道（RFCOMM），照常读取电量、切换降噪、更改耳机设置并弹出连接弹窗，不再需要耳机同时连接电脑自带蓝牙；电脑上唯一的蓝牙适配器交给 Bridge、Windows 已没有蓝牙时同样可用。Windows 也连着耳机时仍优先走 Windows 蓝牙；Bridge 停止推流时控制通道随之关闭。较早的 A2DP Bridge 版本保持原来的行为。EncoDeck.Probe `bridge` 新增 `--rfcomm <uuid>`，可单独验证经 Bridge 打开的通道。
- 只在 A2DP Bridge 中配对过的耳机也会出现在 EncoDeck 中（[#9](https://github.com/TIANLI0/EncoDeck/issues/9)）：Windows 从未配对、或已从 Windows 蓝牙中删除的耳机，只要在 A2DP Windows Bridge 中有连接配置，就作为一台设备列出（需 A2DPWB 后台运行）；Bridge 向它推流时显示“已连接”并经 Bridge 打开控制通道。同一副耳机也在 Windows 中配对时，仍以 Windows 中的设备为准。
- 经 A2DP Bridge 播放时，状态旁显示“A2DP Bridge”徽标，编码标记显示 Bridge 实际使用的编码；悬停徽标可查看码率、采样率以及耳机设置经哪条连接控制。能正常控制时只显示徽标，只有经 Bridge 播放却无法控制时才显示一条简短提示，不再常驻在主页顶部。

### 改进

- 实验室页的 A2DP Bridge 组件更新到 A2DP Windows Bridge 2.0.2-beta.11（上游预发布版，官方构建原样镜像）：支持经 Bridge 控制耳机；切换编码时等音频流就绪后立即切换、只重启一次；不支持的编码卡片自动改用最合适的受支持编码；恢复 LHDC V5 中高档。已安装旧版组件时，实验室页会提示“更新组件”。自行安装的 A2DP Windows Bridge 需自行更新到 2.0.2-beta.10 或更高（在其设置中开启“检查更新时包括预发布版本”）。
- 首页和快捷面板的编码标记统一显示规则：经典蓝牙显示耳机的编码（如“AAC”），LE Audio 连接显示“LE Audio”，编码未知时（耳机返回无法识别的编码、A2DP Bridge 尚未提供编码）不显示编码。导出诊断时附带耳机返回的原始编码编号和未显示的原因。
- 实验室页的 LE Audio、LHDC 和 A2DP Bridge 三张卡片统一为同一布局：标题、编码标签、简介、当前状态、消息条、进度、操作按钮、详细设置、免责声明和使用说明依次排列；LHDC 卡片补上功能简介，主要操作统一用强调色按钮。
- 实验室页的操作结果、警告和错误统一显示在卡片的消息条中，按成功 / 提示 / 警告 / 错误区分颜色，不再覆盖状态说明；操作结束后状态行恢复为组件当前状态。
- 关于页补全致谢：按品牌列出耳机协议与设备适配所参考的全部开源项目，并补上 A2DP Windows Bridge、BTstack 和所用开源库；新增隐私说明与隐私政策链接。
- 关于页“反馈问题”新增版本信息（应用版本与发行渠道、Windows 版本号、架构和 .NET 版本），可一键复制到 Issue。
- 主页不再显示“配色未识别，展示同型号参考素材”提示，配色未知时直接显示同型号素材。
- 导出诊断时附带 LE Audio 切换过程的记录（配对广播、每只耳机的配对结果，蓝牙地址已遮盖），便于排查切换后只有一只耳机连接等问题。
- 开启“原始协议日志”后，漫步者耳机的收发帧也会写入诊断日志（电量、降噪等设置的内容完整记录，其他命令只记录长度），便于排查不应答的型号。

### 修复

- 漫步者 W820NB 三金标版等后续版本连接后反复提示“耳机未应答控制握手”：这些耳机沿用 W820NB 的名称，但不应答 W820NB 的控制帧。现在按型号配置的帧格式无应答时，改用另一种帧格式只读查询一次电量；耳机应答后显示电量并保持连接，降噪和其他设置因格式未知暂不提供。
- OPPO Enco Free4（丹拿版）的连接弹窗只有背景动画、看不到耳机和充电盒：这类素材包把耳机模型放在单独的前景动画里，EncoDeck 以前不绘制。现在前景动画按素材包的位置和时机叠在视频上方（延迟后从右侧滑入，循环播放），电量显示在耳机和充电盒下方。
- OPPO Enco Air5s 等耳机连接电脑时，编码标记不再误显示为 LHDC：耳机报告的是自己设置的高清编码，而 Windows 自带的蓝牙音频不支持 LDAC 和 LHDC。现在 LDAC 不再显示，LHDC 只在实验室的 LHDC 组件启用时显示。Air5s 只接受该型号支持的 SBC / AAC，不再猜测其他编号；经典蓝牙连接期间每 5 秒重新读取一次编码，断开、重连或切换到 LE Audio 时清除上一次连接的编码。
- OPPO Enco X3 切换到 LE Audio（[#12](https://github.com/TIANLI0/EncoDeck/issues/12)）：另一只耳机以自己的 LE 地址加入时不再被忽略，并按它实际的 LE 身份检查绑定和连接，等待时间延长到 30 秒；加密配对失败后改用新的配对对象重试 Just Works，不再中途报错“在意外的时间调用了方法。 (0x8000000E)”；主耳配对后先等耳机经 LE 恢复控制连接、告知耳机主机已改用 LE 传输，再配对另一只耳机（X4 不受影响）。X3 实机测试中这一步已被耳机确认，但另一只耳机仍无法与电脑建立 LE 连接（`0x3E`），问题仍在排查。
- 通过 Swift Pair（快速配对）连接的 OPPO Enco Air5s 等不支持 EncoDeck LE Audio 切换的耳机，重新连接后不再一直提示“LE Audio 配对不完整：主耳 LE 绑定缺失”而无法控制：快速配对在经典蓝牙配对之外留下的 LE 绑定不再阻止经典蓝牙控制通道。
- OPPO 耳机在控制页通过双设备连接让耳机去连接另一台设备时，不再先提示“耳机拒绝”、过一会儿又连上：耳机接受请求后要几秒才连上手机，现在最多等待约 9 秒确认连接。
- 小米 / Redmi 耳机以 LE Audio 连接、只戴一只时也能控制（[#11](https://github.com/TIANLI0/EncoDeck/issues/11)）：经典蓝牙控制通道打不开时，改走耳机已绑定、已连接的 LE Audio 链路上的 BLE 控制服务，不扫描或连接附近的其他设备；LE Audio 连接时优先走已连接的 LE 控制服务，不再先等待失效的经典蓝牙服务。控制数据写入卡住时会重新打开连接，不再在未完成认证的情况下继续；查询经典蓝牙控制服务（SDP）超时不再让连接一直停在“正在连接”。
- LE Audio 下只戴一只耳机、另一只在充电盒中时，不再提示“LE 仅连接一只耳机”；OPPO 以外的耳机只在两只都报告不在盒中时才提示。经典蓝牙仍连接时，小米等通过经典蓝牙控制的耳机显示实际的控制状态，不再一直显示“等待 LC3 连接”。
- WH-1000XM5 的控制通道可以打开：该型号（固件 2.5.1）与 XM6 一样把控制服务的 SDP 协议描述符报成 `RFCOMM:00000000`，Windows 因此拿不到通道号，此前会直接回退到 BLE 并报告找不到控制端点。现在经典链路在线时同样直连已知通道 9，握手、电量、降噪读写、EQ 与各开关回读均已在真机验证。
- 英文等较长文字下，快捷面板和主页的降噪模式、降噪档位按钮不再把单词从中间断开（如“Transpare/ncy”）：标签只在单词之间换行、居中显示，单词过长时略微缩小字号；同一行按钮保持等高。
- 窗口较窄或界面语言文字较长时，实验室和关于页的按钮、编码标签和链接会自动换行，不再超出卡片被截断。
- 实验室页遇到意外错误（组件后端返回异常数据、A2DP Bridge 请求失败、检查更新失败等）时不再静默失败或停在“正在…”状态：错误显示在消息条中，过长的错误输出会截断，完整内容写入日志。
- 实验室页快速连续点击时不再因同时弹出两个确认对话框而失败。
- 关于页“第三方声明”在电脑上没有能打开 .md 文件的程序时，改为打开在线版本。
- LE Audio 卡片不再显示关于残留经典蓝牙“耳机”端点的提示（其中型号固定写成了“OPPO Enco X4”）。

### 移除

- 实验室页的 A2DP Bridge 卡片不再提供连接配置选择、连接 / 断开、添加耳机和耳机音量（[#9](https://github.com/TIANLI0/EncoDeck/issues/9)）：这些统一在 A2DPWB 窗口中管理（“打开 A2DPWB”），避免 EncoDeck 显示的配置与 A2DPWB 不一致。卡片保留后台状态、正在使用的编码与码率、启动 / 退出后台、适配器管理和随 EncoDeck 启动等功能。

## [1.11.0] - 2026-10-27

### 新增

- “实验室”页新增 A2DP Bridge 卡片（位于 LHDC 下方），接入 [A2DP Windows Bridge](https://github.com/SeiyaFunaokaJP/A2DP-Windows-Bridge)：它接管一个独立的 USB 蓝牙适配器，以 LDAC、LHDC V5、aptX HD 等编码向耳机发送声音，不需要测试签名驱动。卡片可下载组件、启动和退出后台，为独立适配器分配 WinUSB 或恢复驱动（Windows 正在使用的蓝牙适配器不提供分配操作），提示缺少的固件；可以直接为 EncoDeck 当前的耳机或扫描到的耳机创建连接配置（首次连接时完成配对），之后连接或断开，显示编码、码率、采样率和音源，调节耳机音量。已自行安装 A2DP Windows Bridge 时直接使用它。可选“EncoDeck 启动时同时启动 A2DPWB 后台”。
- 耳机通过 A2DP Bridge 连接时，主页、快捷面板和托盘显示“已通过 A2DP Bridge 连接”和实际编码，不再显示为未连接（[#9](https://github.com/TIANLI0/EncoDeck/issues/9)）。只经 Bridge 连接时 Windows 看不到耳机，主页会说明电量和耳机设置暂不可用；支持双设备连接的耳机同时连接电脑蓝牙时，EncoDeck 照常控制。
- 实验室的 LHDC 与 A2DP Bridge 组件可以卸载。LHDC 只有在所有耳机都恢复 Windows 音频后才能卸载；A2DP Bridge 卸载时可以一并把它占用的适配器交还给 Windows（一次管理员授权），并移除指向它的开机启动项，A2DPWB 的设置文件夹（配对、固件）保留。
- 组件可以独立于应用更新：有新的组件版本时，实验室页会提示“更新组件”（每天最多自动检查一次，也可以点击“检查更新”）。只接受与当前应用兼容、且大小和 SHA-256 与发布文件一致的组件；更新完成后旧版本即被删除。A2DP Bridge 后台空闲时会自动从新版本重新启动。
- 实验室卡片标题下用与主页相同的编码标记列出支持的编码：A2DP Bridge 为 LDAC、LHDC V5、aptX、AAC、SBC XQ、SBC，上游仍为实验性的 aptX HD、aptX LL、Opus 以描边样式区分；LHDC 卡片标出 LHDC V5，LE Audio 卡片标出 LC3。
- 商店版不下载或启动组件，但会连接自行启动的 A2DP Windows Bridge 并显示状态。
- 导出诊断时附带 A2DP Bridge 的诊断信息（蓝牙地址已遮盖）。EncoDeck.Probe 新增 `bridge`（只读查看 A2DP Bridge 后台）和 `components`（查看、检查更新并按应用相同方式下载组件）命令。

### 改进

- LHDC 与 A2DP Bridge 组件改为各自独立发布，不再随每个应用版本重新构建：更新 EncoDeck 后不必重新下载约 120 MB 的 LHDC 组件，更新前已安装的组件继续可用。预览版也可以使用 LHDC 组件。
- 组件下载不再经过 GitHub API，不受匿名访问频率限制；按固定的大小和 SHA-256 校验，中断后从断点续传。A2DP Bridge 组件在 EncoDeck 的发布不可用时自动改用上游官方发布。旧版按应用版本存放的 LHDC 组件会在安装新组件时清理。
- LHDC 组件固定从 LHDC-Win 0.8.8 的指定提交编译，同一组件版本始终对应同一份源码。
- README 和商店版提示中的下载链接改为指向最新正式版。

## [1.10.0] - 2026-10-27

### 新增

- 传统蓝牙连接时，在主页和快捷面板的连接状态旁显示耳机报告的音频编码（SBC、AAC、LDAC、aptX 系列、LHDC），样式与 LE Audio 的 LC3 标记一致；连接期间刷新时会重新读取。
- “实验室”页 LE Audio 卡片新增“禁用耳机麦克风”开关：隐藏耳机的麦克风端点（与声音设置中的“禁用”相同，不需要管理员权限），防止游戏等应用打开耳机麦克风后，Windows 把 LE Audio 切到双向通话配置而导致播放音质下降。扬声器端点不受影响；重新配对后需再次开启。
- 新增独立的“关于”页面（导航栏底部）：版本与更新、开发者、赞助和法律信息从设置页移到这里，并新增问题反馈、致谢和设备兼容性、更新日志链接；应用内更新完成后也改为打开此页。
- 扩展水月雨 MOONDROP GAIA 适配：按设备能力发现及有效回读，实验性开放 LDAC / LC3、入耳检测、空间音频（关闭 / 固定 / 头部跟踪）、动态低音和左右声道交换。所有设置写入后回读确认；新增功能尚未在真机验证，不包含 9ECA EQ / PEQ 或 OTA。
- 索尼耳机以 LE Audio 连接时改用耳机的 BLE 控制通道，WH-1000XM6 可读取电量、切换降噪；打不开控制通道时提示如何切回经典音频。索尼 EQ 在设备上报 10 段增益时显示频段曲线，手动和自定义预设可调整各频段（写入尚未真机验证）。
- 新增三星 Galaxy Buds2、Galaxy Buds2 Pro、Galaxy Buds4 Pro：左右耳与充电盒电量、关闭 / 降噪 / 通透、六组预设 EQ；Buds4 Pro 另有自适应模式和 5 档降噪强度，Buds2 / Buds2 Pro 可锁定触控（各手势原有设置保持不变）。充电状态只在耳机状态数据含充电字段时显示。
- 新增 Google Pixel Buds Pro、Pixel Buds Pro 2：左右耳与充电盒电量及充电状态、关闭 / 降噪 / 通透、五组预设 EQ、固件版本。
- 新增 Bose QuietComfort 45、QuietComfort Ultra Headphones (2nd Gen)：电量、固件版本，以及“安静 / 感知”两种内置模式的切换。
- 新增 Nothing Ear (a)、Nothing Headphone (1)、CMF Buds 2、CMF Buds Pro 2：电量与充电状态、关闭 / 降噪 / 通透、预设 EQ、固件版本。CMF Buds 2 的 EQ 需固件 1.0.1.50 及以上；Headphone (1) 仅在高级 EQ 关闭时提供预设。
- 以上 11 款依据社区项目 [HeyBuds](https://github.com/abaichuan1017/HeyBuds) 的协议实现移植，按协议实现、尚未真机验证。各项设置在耳机回读后才显示，写入也以回读结果为准；暂无产品图片，使用通用插图。详见[兼容性说明](docs/COMPATIBILITY.md)。
- 新增华为 FreeBuds 6、FreeBuds 7、Eyewear 3，并识别 FreeClip 2 典藏版、FreeBuds SE 4 ANC 的蓝牙名称。新增 HONOR CHOICE Earbuds X5 / X5 Pro 的电量与降噪 / 通透 / 关闭。功能范围依据 [OpenFreebuds](https://github.com/melianmiko/OpenFreebuds)、[HuaweiPods](https://github.com/Nshpiter/HuaweiPods)、[EZBuds](https://github.com/CenSher/EZBuds) 等社区项目的实机记录，EncoDeck 尚未真机验证，详见 [兼容性列表](docs/COMPATIBILITY.md#华为)。
- 华为耳机新增：FreeBuds 6i、Pro 5、FreeLace Pro 2 的通透“人声增强”；FreeBuds 6 / 7、Pro 5、FreeClip 2 的智能音量调节，FreeBuds 7 / 7i、Pro 5、FreeClip 2 的点头 / 摇头接听（均在耳机返回状态后才显示）；FreeBuds 7i、Pro 4 的左右耳佩戴状态；支持双设备的型号显示已连接设备列表（只读）。
- FreeBuds 4E / 5、FreeClip 新增预设 EQ，FreeBuds 7、Pro 5 提供 7 种场景音效，FreeClip 2、FreeArc 增加运动音效；FreeBuds Pro 4 开放降噪 / 通透 / 关闭，FreeBuds 7i 开放游戏模式与双设备连接，FreeBuds 3 开放电量。
- 小米 / Redmi 耳机新增左右耳手势设置、佩戴状态与佩戴检测开关、查找耳机、自动接听、自适应降噪和自定义 EQ 曲线编辑；空间音频可在关闭 / 开启 / 头部跟踪之间切换。每项功能只在耳机给出有效回读后显示，写入以回读确认，未识别的手势功能只显示不改写。查找耳机在任一耳机佩戴中时拒绝播放。
- 小米 / Redmi 耳机名称不在型号目录中时，按耳机报告的 VID/PID 识别型号，新增识别 Redmi Buds 3 / 3 Pro、Redmi AirDots 3 Pro 等。功能按协议实现，尚未在 Windows 真机验证，详见 [设备兼容性](docs/COMPATIBILITY.md#小米--redmi)。
- vivo / iQOO 新增手势设置（左右耳双击、长按功能、长按切换的降噪模式）和佩戴检测开关，耳机回报当前设置后才显示。vivo TWS 3e 依据社区真机记录开放，其他型号需开启实验功能；均未在 EncoDeck 真机验证，详见 [vivo 适配说明](docs/COMPATIBILITY.md#vivo--iqoo)。
- vivo TWS 5 新增双设备列表：显示已配对设备，可连接、断开其他设备或移除未连接的设备，每次操作以耳机回报的列表确认；同系列其他声明双连的型号需开启实验功能。
- 漫步者 W820NB 新增环境声音量（−3～+3）、游戏模式和定时关机；W820NB 双金标版另有按键循环模式和预设音效；新增 W200BT Plus（音效、定时关机）。各项均在耳机回读后显示；游戏模式和定时关机在连接完成后再读取，耳机不应答时也不会拖慢电量和降噪的显示。
- 新增漫步者 W860NB PRO、花再 Evo Pro、FitBuds Turbo、FitClip Ultra、X5 Pro：电量，按型号的降噪 / 防风降噪 / 环境声，FitBuds Turbo、FitClip Ultra 的游戏模式；X5 Pro 的游戏模式和佩戴检测为实验功能。依据社区真机记录，尚未在 EncoDeck 真机验证，详见 [漫步者适配说明](docs/COMPATIBILITY.md#漫步者)。
- 森海塞尔 MOMENTUM 4 / MOMENTUM 5 / ACCENTUM Plus / HDB 630 / MOMENTUM TW 4 新增声音模式与用户 EQ（MOMENTUM 4 五段、MOMENTUM 5 八段，0.1 dB 步进；MOMENTUM 4 固件 3.x 起），写入后回读整条曲线确认。尚未真机验证，详见 [森海塞尔说明](docs/COMPATIBILITY.md#森海塞尔与-usb-24g-接收器)。
- 森海塞尔头戴耳机新增自适应降噪与抗风噪（按耳机回读开放），以及已配对设备列表；MOMENTUM 4 可连接列表中的设备，连接前后都会重新读取列表确认。应用不会发送断开或删除配对命令（部分固件的“断开”会清除配对）。
- 森海塞尔 MOMENTUM TW 4 新增查找耳机（左右耳分别响铃，以耳机回报为准，50 秒后自动停止，响铃前先确认）和已配对设备列表。
- 新增森海塞尔 MOMENTUM 5、HDB 630 型号识别。
- 水月雨 EDGE、太空漫游2 新增 EQ 预设与五段用户 PEQ：只调整各段增益，频率、Q 等参数按耳机读回值保留，写入后逐字节回读确认；其他申报 EQ 能力的型号须开启实验性功能。尚未在本项目真机验证，详见 [水月雨说明](docs/COMPATIBILITY.md#水月雨-moondrop)。
- 新增水月雨 U.C.T.S 型号识别；EDGE 2 改为经典蓝牙 RFCOMM 通道 1，降噪支持关闭 / 降噪 / 通透 / 抗风噪 / 自适应（实验性）。
- 索尼：环境声档位（标准 / 聚焦人声）与环境声级别 1–20、说话即对话、DSEE、摘下暂停、多点连接开关、触控面板开关、按键功能分配和自动关机。均只在耳机上报该功能并读回状态后显示，写入后重新读取确认；按协议实现，尚未真机验证。
- 索尼：两个经典蓝牙控制服务都不可用时，尝试通过 BLE 连接控制通道。
- AKG N400NC / N200NC / N700NCM2 / Y600：改用 BLE 控制通道（经典蓝牙作为备用），新增 9 个预设 EQ、环境感知 / 对话模式、充电状态和固件版本。尚未真机验证。
- AKG：耳机的 BLE 控制地址与经典蓝牙地址不同时，会短暂扫描名称相同（或带“-LE”后缀）的设备，仅在恰好找到一台时连接，并在本次运行期间记住该地址。
- AKG N5 / N9 Hybrid：新增充电状态与充电盒电量；降噪改为实验性功能，需在设备页开启“AKG Hybrid 实验性功能”。
- USB 2.4G 游戏耳机新增识别：HyperX Cloud Alpha 2、HyperX Cloud III S Wireless、SteelSeries Arctis Nova 7、JBL Quantum 910 Wireless、Logitech G PRO X 2 LIGHTSPEED、雷蛇 Barracuda 与 BlackShark V3（BlackShark V3 / V3 Pro 仅识别，不发送命令）。
- 新增以下接收器的电量读取：迈从 V9 PRO、雷蛇 Barracuda Pro / Barracuda、HyperX Cloud Alpha 2 / Cloud III S、SteelSeries Arctis Nova 7、Logitech G PRO X 2、漫步者 HECATE G3 Max；Nova 7、G PRO X 2 与 G3 Max 同时显示耳机是否已无线连接，JBL Quantum 910 仅在耳机主动上报时显示。这些读取已由社区项目在真机上确认，EncoDeck 尚未真机验证，详见 [USB 2.4G 专用查询](docs/COMPATIBILITY.md#usb-24g-专用查询)。
- 雷蛇 BlackShark V2 Pro (2023) 新增充电线状态。
- 雷蛇 Barracuda X（`1532:0550` 接收器）新增耳机设置：“声音”页的 EQ 预设与 10 段自定义 EQ，“控制”页的勿扰与自动关机。耳机无线连接且设置读回有效后才显示，每次更改都读回确认，未确认时恢复为耳机实际的值。读写流程已由社区项目在真机上确认，EncoDeck 尚未真机验证；`0552` 接收器与 Barracuda（`053C`）仍只显示电量。

### 改进

- 检测到新版本（GitHub 版或商店版）后，导航栏的“关于”显示小红点，悬停提示“有新版本可用”；安装更新后消失。
- LE Audio（LC3）连接时，降噪控件（主页、快捷面板、托盘菜单、快捷键）置灰，不再发出会被耳机拒绝的切换；“实验室”页说明切换到 LE Audio 后需在耳机上手动切换降噪。Enco X4 实测在 LE Audio 模式下不接受来自电脑的降噪切换。
- 华为预设 EQ 只显示耳机自己列出的预设；耳机正在使用自定义或未知音效时显示原始编号，不再套用名称。
- 按社区实机记录修正 FreeBuds Pro 3 / 7i 的降噪档位对应和 Pro 5 的音效名称；电量为 0 的部件按“未上报”处理，不再显示 0%。
- 小米 / Redmi 降噪档位改为“轻度 / 均衡 / 深度”、通透档位改为“标准 / 人声增强 / 环境声增强”命名；Redmi Buds 6 Play、REDMI Buds 8 Active 等没有降噪硬件的型号不再显示降噪。
- 小米 / Redmi 设置改为逐项读取，单个不支持的设置不再让其他设置一起读取失败；耳机主动推送的电量变化会即时更新界面。
- vivo / iQOO 耳机没有经典蓝牙控制服务时，改用 BLE GATT 控制通道。
- 漫步者真无线耳机的充电盒离线时不再显示旧的盒电量。
- 修复 vivo / iQOO 耳机报告未收录的音效编号时，音效名称显示为“音效 {0}”这样的占位文本。
- 水月雨 NEKOCAKE 改用经典蓝牙 RFCOMM 通道 1，不再显示其不存在的降噪与电量通道；ROBIN 采用公开的降噪读写映射（实验性）。
- 森海塞尔型号码去掉末尾的空字符；通知注册按型号覆盖电池、音频、EQ、已配对设备、降噪、通透与查找。
- 索尼预设名称为空的固件（如 WF-LC900、WH-1000XM3）改为显示预设名称；WH-1000XM6 只显示固件实际应用的预设。
- Barracuda X 替换接收器 `1532:0550` 改用社区真机测试过的读取流程，不再发送未经确认的握手与链路查询；接收器忙时自动重发。详见 [Barracuda X 适配说明](docs/COMPATIBILITY.md#razer-barracuda-x)。
- USB 接收器的电量应答校验更严格：BlackShark V2 Pro (2023) 只采用带完整帧标记的应答，HECATE G3 Max 关机时显示未连接而不是 0%。

### 修复

- 修复 LE Audio（LC3）连接后，耳机从充电盒取出或佩戴时电量、充电和佩戴状态停留在连接时的值，并因此误判“未佩戴”而无法切换降噪：控制耳切换到另一只耳机后，EncoDeck 现在会在 30 秒内通过定时电量查询发现并改用另一只耳机；降噪和贴合度检测在因未佩戴拒绝前会先重新读取佩戴状态。
- 修复索尼头戴式耳机连接约 15 秒后电量显示为 0%，以及 LE Audio 下未命名的索尼 EQ 预设显示为“EQ 48”之类编号。
- 修复华为耳机写入设置时，耳机正常的写入应答被误判为拒绝，导致降噪、EQ、佩戴检测等设置显示失败。荣耀耳机同样接受这种应答。
- 修复华为耳机超过 255 字节的应答被截断、导致后续数据错位的问题（社区记录 FreeBuds Pro 5 设备信息为 282 字节）。
- 修复 FreeBuds 5i 连接后因未应答耳机的数据能力请求而被耳机断开。
- 修复华为 / 荣耀耳机点击“降噪”或“通透”模式按钮时提示不支持；现在会保持耳机当前的档位。
- FreeBuds Pro 5 等写入降噪后不应答、首次回读仍为旧值时，改为继续回读确认，不再误报失败。
- 修复部分小米 / Redmi 耳机鉴权应答计算错误，导致后续设置被耳机拒绝的问题。
- 修复小米 / Redmi 耳机应答中的状态字节被误当作序号，导致耳机拒绝设置时只显示超时的问题。
- WF-C700N 固件 2.0.5 会确认但不执行降噪切换，现会提示升级固件，不再显示为切换成功。

## [1.9.0] - 2026-10-26

### 新增

- 新增“实验室”页面：LE Audio（LC3）切换与 LHDC 设置从音效页移入，音效页只保留日常调音。
- 新增漫步者 28 款真无线耳机（Lolli、LolliPods、LolliClip、AtomBuds、Atom 等系列）：显示左右耳与充电盒电量，按型号使用经典蓝牙或 BLE 控制通道；降噪仅在耳机返回状态后显示。尚未真机验证。
- 新增 Razer Barracuda X 替换接收器 `1532:0550` 的无线连接、电量及充电线状态查询。尚未真机验证，详见 [Barracuda X 适配说明](docs/COMPATIBILITY.md#razer-barracuda-x)。

### 改进

- LE Audio 切换在 Windows 11 24H2 及更新版本上改用系统成组配对：由 Windows 发现并配对另一只耳机，只接受同一副耳机的另一耳，双耳与传统蓝牙节点归入同一设备。配对进行中不会重复提交，单次配对 60 秒超时；系统不支持时沿用逐耳配对。Probe `le-audio --pair` 可加 `--legacy-pairing` 对照。
- 加强 LC3 控制通道保护：按设备识别左右耳；主耳 LE 配对缺失但另一耳仍有 LE 配对时，不再打开传统蓝牙控制通道。
- 首页和控制页的多设备连接列表会记住上次耳机报告的设备（不保存蓝牙地址）：打开应用时先显示上次记录，耳机回报后再替换为实时列表，在此之前不能连接、断开或移除设备。
- USB 游戏耳机查询失败时，日志会记录卡在哪一步，便于排查。
- 更新 LE Audio 左右同步说明：成组配对后实测仍经常左耳晚一帧（约 7.5 ms），详见 [LE Audio 说明](docs/LE_AUDIO.md)。

### 修复

- 修复 Windows 快速设置耳机面板因窗口边框计算不准导致的宽度、高度和位置偏差。

## [1.8.0] - 2026-10-25

### 新增

- 新增经典音频输出管理：双耳 LE 链路及对应的 LE 音频输出就绪时，尝试将默认输出切到 LE Audio，并禁用残留的经典 A2DP 输出，减少误选后单耳有声的问题；也可手动禁用或恢复，恢复传统蓝牙前会先重新启用。LE 链路就绪不代表双耳播放和同步已验证，详见 [LE Audio 说明](docs/LE_AUDIO.md)。
- OPPO Enco X3 新增标准通透 / 人声增强档位及实验性 LE 配对入口；LE 配对与双耳播放尚未在 Windows 真机验证。
- Enco Free4 标准版与丹拿版新增“智能音量调节”开关（耳机返回状态后才可操作），并核对 EQ 固件门槛、六段自定义 EQ、共享长按降噪循环及空间音频能力。尚未真机验证，详见 [Free4 适配说明](docs/COMPATIBILITY.md#enco-free4-标准版--丹拿版)。
- 新增 Razer Barracuda X 2022 接收器 `1532:0552` 的无线连接、电量及充电线状态查询，区分接收器已插入与耳机已无线连接；其他接收器版本仍仅识别。尚未真机验证，详见 [Barracuda X 适配说明](docs/COMPATIBILITY.md#razer-barracuda-x)。
- Probe 新增 `le-audio` 与 `multipoint-off` 诊断命令，可观察双耳链路并确认关闭双设备连接；诊断包补充 LE 链路状态。

### 改进

- 改进实验性 LE Audio 切换：先关闭双设备连接并回读确认，再清理旧配对；等待双耳连接，分别显示已配对、单耳在线与等待连接。保留 LE 配对时禁止从应用重新开启双设备连接，避免干扰 LC3 连接。
- 改进 LE Audio 重连与 BLE 控制：用 Windows 配对名称识别双耳，另一耳上线后可恢复控制；控制耳失联后重新握手，改善通知与应答匹配，避免混用两耳数据或误判命令完成。
- 改进索尼控制通道连接：使用需认证的加密连接，握手失败后尝试备用服务，重连优先复用成功的服务；补齐应答超时重传及重复通知处理，并增加连接诊断信息。WH-1000XM6 控制中断问题已补充模拟测试，仍需真机复测，详见 [索尼控制通道说明](docs/COMPATIBILITY.md#索尼)。

### 修复

- 修复 OPPO 双设备管理：按耳机实际支持的命令显示连接、断开、移除及优先设备操作；操作后回读确认，等待期间防止重复操作，空列表正确清除旧记录。不支持远程管理的固件保留双设备连接开关和设备列表，并提示到对应设备的蓝牙设置中操作。
- 修复 Windows 快速设置耳机面板再次打开或显示器缩放变化后宽度不匹配的问题。
- 修正控制页游戏模式标题和说明的本地化文本。

## [1.7.0] - 2026-10-24

本版本合并原计划 1.6.0 的全部更新，并加入荣耀及森海塞尔 MOMENTUM TW 4 适配。

### 新增

- 新增荣耀耳机支持：Earbuds 2 SE / 2 Lite、3 Pro、3i、3i 尊享版、X3、X3i、X5 共 7 款，按型号提供电量、降噪 / 通透、降噪档位、佩戴检测、双设备连接及耳机返回预设后的 EQ；X3 目前仅识别和显示产品图。尚未真机验证，范围见 [兼容性列表](docs/COMPATIBILITY.md)。
- 新增森海塞尔 MOMENTUM TW 4 控制：降噪 / 关闭 / 通透、标准降噪 / 抗风噪、Smart Pause 佩戴检测、低延迟模式，以及左右耳单击、双击、三击和长按自定义。功能在耳机有效回读后显示；暂不支持 EQ、双设备管理、查找耳机或固件更新。尚未真机验证。
- 新增实验性 LE Audio（LC3）连接：支持的 OPPO 耳机可完成双耳配对，并通过 BLE 使用电量、降噪等控制；首页和托盘快捷面板显示 LC3 标记。目前主要用 OPPO Enco X4 验证，需要 Windows 11 24H2 或更新版本及支持 LE Audio 的蓝牙适配器和驱动。兼容性、切换步骤和同步限制见 [LE Audio 说明](docs/LE_AUDIO.md)。
- 新增传统蓝牙恢复引导：清理本机上的双耳 LE 配对及关联配对后，可直接打开 Windows 蓝牙设置，通过“添加设备”重新配对。
- 新增首页多设备切换：连接多副耳机时，点击设备名称即可选择当前控制的设备，也可直接进入设备管理。

### 改进

- 自动设备选择优先使用最近连接的设备并保留手动选择；USB 接收器不会抢占已连接的蓝牙耳机。
- 设置页直接显示新版本更新日志；开启自动检查更新后，启动和打开主窗口时检查，安装包版仅在托盘后台运行时仍会每天检查。
- 商店版更新衔接：系统开始更新应用时自动退出，减少“应用正在使用中”对升级的影响，并在更新后自动重启。

## [1.5.0] - 2026-10-24

### 新增

- 新增水月雨 MOONDROP 支持（17 款及系列识别）：电量，以及按型号提供的降噪 / 通透 / 抗风噪 / 自适应、增益、LED、提示音开关与音量、双耳触控手势、LHDC / 双设备连接切换。EDGE 已在 Windows 真机（固件 1.3.0）验证；手势中的音量动作等推断功能需在设备页开启“实验性功能”后使用。暂不支持 EQ、空间音频和头部跟踪。
- 新增 AKG N5 Hybrid、N9 Hybrid 支持：电量、降噪 / 环境声（耳机确认后显示）。
- 新增森海塞尔支持（11 款）：电量与固件版本；MOMENTUM 4、ACCENTUM、ACCENTUM Plus 另支持降噪 / 通透切换。
- 新增 USB 2.4G 游戏耳机识别（34 款）：漫步者 HECATE、达尔优、雷柏、迈从、雷蛇。迈从 X9、雷蛇 BlackShark V2 Pro（2020 / 2023）可读取电量，其他型号仅在接收器提供标准电量时显示。接收器插着不代表耳机已开机；同时连着蓝牙耳机时优先显示蓝牙耳机。

### 改进

- 水月雨及新增品牌的产品图改为按型号在线下载并缓存，不再随安装包附带；EDGE / EDGE2 改为头戴式展示。
- 耳机刚连上、控制通道暂时被占用时会继续重试，不再直接显示“控制通道不可用”；连接错误提示改为中英文本地化。
- 功能支持页只显示“支持 / 不支持”，不再列出未知能力和冗长的协议说明。

### 修复

- 修复头戴式耳机首页重复显示右耳电量。
- 修复连接出错后一直停在“正在连接”，以及连接过程中耳机断开仍显示为可控制。
- 修复设备素材下载完成时偶尔因文件被占用而失败。

## [1.4.0] - 2026-10-23

### 新增

- 新增索尼耳机支持（46 款）：电量与充电状态、降噪 / 环境声，以及耳机提供的预设 EQ。
- 新增 AKG N400NC、N700NCM2、N200NC、Y600 支持：电量、降噪 / 环境声、摘下暂停 / 戴上播放；N700NC、N5 Hybrid、N9 Hybrid 暂时只能识别和显示产品图。
- 小米 / Redmi 新增降噪档位、预设 EQ、双设备连接、空间音频与头部跟踪、提示音量，按型号能力显示可用功能。
- 华为新增空间音频与头部跟踪开关。
- 新增“蓝牙关闭时不随快速设置显示耳机面板”选项。
- 控制页双设备列表显示每台设备的完整蓝牙地址。

### 改进

- 优化头戴式耳机的连接弹窗和托盘面板。

### 修复

- 修正小米 / Redmi 状态读取。

### 移除

- 受 Windows API 限制，撤回 1.3.0 的“连接设备”：它只建立控制通道，并不会让 Windows 连上耳机音频，界面却显示已连接。耳机未连接时改为“在 Windows 中连接”，打开系统蓝牙设置；连上后 EncoDeck 自动接管。

## [1.3.0] - 2026-10-23

### 新增

- 首页和设备列表新增“连接设备”：对已配对、未连接的耳机尝试建立蓝牙控制连接，成功后读取耳机状态；失败可重试，并提示通过 Windows 蓝牙设置连接。手动连接设有超时，同一设备的重复请求共用一次连接尝试。

### 改进

- 重写中英文 LHDC 使用说明，功能卡片常驻显示免责声明并提供教程入口；教程补充测试模式、安全启动、内存完整性、驱动安装、常见问题及停用恢复步骤。

## [1.2.0] - 2026-10-23

### 新增

- 非商店 x64 版新增实验性 LHDC V5：可选择设备、采样率、位深、码率、自适应码率，并可启用或恢复 Windows 音频。
- LHDC 组件每次发版时从 LHDC-Win 仓库全新编译并上传到同版本 Release；应用按版本下载，支持进度、取消、重试和 SHA-256 校验，普通安装包不捆绑组件。驱动仍为测试签名，需满足加载条件，播放兼容性仍需真机验证。商店版禁用 LHDC，并显示原因和非商店版下载入口。
- 无原厂动画的型号使用自身产品图的通用动效，并遵循系统动画设置。

### 改进

- 改进华为首页深浅色动画和重连弹窗的素材选择、时序与电量展示，避免旧缓存中的首次配对教程被当作重连动画播放。

## [1.1.1] - 2026-10-22

### 修复

- 修复宽屏首页切换降噪模式后耳机已切换、但界面按钮停在旧状态的问题。

## [1.1.0] - 2026-10-22

### 新增

- 新增多品牌支持：vivo / iQOO（43 款）、华为（24 款）、小米 / Redmi（系列识别）、漫步者（W820NB、W200BT 及系列识别）。协议移植自 OppoPodsManager，尚未真机验证。
- 新增 50 款 realme / DIZO / 老款 OPPO、一加型号（电量、佩戴、固件）。
- 没有产品图时显示新的单色耳机图标（源文件见 `docs/art`）；头戴、颈挂设备只显示一个电量。
- 部分设备连接参考 [HeyBuds](https://github.com/abaichuan1017/HeyBuds)；Mac 用户推荐使用 HeyBuds。

### 改进

- 首页宽屏时左侧耳机区域固定、右侧控制区单独滚动，耳机图大小随窗口高度自适应。
- 连接弹窗重新排版：设备名与电量左对齐，耳机图居中。

### 修复

- 修复托盘面板切换降噪后高度不再随内容变化；修复演示模式下切换模式时首页动画闪烁。

## [1.0.1] - 2026-10-22

### 修复

- 修复商店版无法下载设备素材：MSIX 包的数据改存到应用自己的 LocalState 目录，首次启动自动迁移原有设置和设备缓存。
- 修复从自定义 EQ 切换到预设 EQ 后界面仍显示自定义预设、且无法直接切回该自定义预设的问题。

## [1.0.0] - 2026-10-22

### 新增

- 诊断参数 `--model-preview <模型> <产品ID> <颜色> <名称>`：用示例状态打开指定型号的首页，便于检查模型。

### 改进

- 3D 模型加载时不再先显示产品图占位，渲染出第一帧后直接淡入；加载失败仍显示产品图。

### 修复

- 修复首页 3D 模型周围有一块颜色不同的矩形：模型改为透明叠加，浅色、深色主题一致。

## [0.7.2] - 2026-10-22

### 新增

- 上架 [Microsoft Store](https://apps.microsoft.com/detail/9PN6D8G1K9WZ)。商店版为 MSIX 包（x64 / ARM64），开机自启改用系统启动任务（可在任务管理器“启动应用”中管理）。
- 商店版应用内更新：设置 › 更新 通过 Microsoft Store 检查并安装新版本，完成后自动重启；“自动检查更新”开启时启动后检查一次，有新版本时发托盘通知（全屏游戏时不打扰）。安装包版仍从 GitHub Releases 更新。
- 新增[隐私政策](PRIVACY.md)。

## [0.7.1] - 2026-10-22

### 修复

- 修复重启后首页布局跳动：空间音频行与设备管理卡片按缓存的机型能力显示，不再等耳机读回数据后才出现。
- 快速设置上方的耳机面板在显示期间保持在置顶窗口最上层，不再被其他置顶窗口遮住。

## [0.7.0] - 2026-10-22

### 新增

- 新增全局快捷键（设置 › 快捷键）：可绑定“降噪 / 通透切换”“下一个模式”以及直接切到降噪、自适应、通透、关闭。在任何程序中（包括全屏游戏、EncoDeck 只在托盘时）都能用，默认不设置；组合键被占用时直接提示。

### 修复

- 修复快速设置上方的耳机面板切换到更高的模式（如降噪）后因放不下而消失，现在放不下时改为贴在快速设置卡片旁边。
- 修复音效页空间音频不显示耳机当前模式。
- 修复游戏音效强化开启时切换调音的提示问题：先重新读取游戏模式与音效再决定是否提示，同一时间只弹一个对话框；命令出错后按钮不再一直不可用。

## [0.6.0] - 2026-10-21

### 新增

- 首页支持 `.vfxms` 实时 3D 模型（Enco X3、Free4、Free4 丹拿版、Clip 等，此前只有 X4 的预渲染转盘），用 Direct3D 11 实时渲染（PBR、MSAA、透明背景）。任意方向拖动旋转（带惯性），滚轮缩放，空闲时自转，操作结束约 10 秒后回正，双击复位；只在画面变化且窗口可见时绘制，离开首页即释放显卡资源。
- 应用内更新：设置 › 更新 显示当前版本，可手动检查 GitHub Releases；“自动检查更新”（默认开启）在后台下载新版本并发一次托盘通知（全屏游戏时延后），“接收预览版”（默认关闭）可选择预发布版本。安装包下载后校验大小与 SHA-256，只有用户确认后才静默安装并自动重启。
- 设置新增“设备素材”：显示当前耳机素材的下载状态与进度、上次更新时间、文件数与缓存大小；失败时用通俗文字说明原因并继续使用已有素材，可重新拉取或打开缓存文件夹。
- 新增诊断开关 `--popup-preview`：不连耳机即可预览任意素材的连接弹窗。

### 改进

- 连接弹窗按素材配置布局：循环播放连接动画，支持背景色、夜间版本、电量横排或竖列、入场动画、标题与自动关闭时间；产品图类弹窗改为紧凑高度。素材没给电量颜色时按画面亮度选深 / 浅色文字。

### 修复

- 修复连接弹窗的开盖动画被系统当成媒体播放（出现在系统媒体控件、占用音频输出，可能把多点连接耳机的音频从手机抢到电脑）。现在只解码画面，不打开音频流。

## [0.5.0] - 2026-10-21

### 新增

- Windows 11：打开快速设置（Win+A）时，耳机面板（电量、降噪）贴在快速设置卡片正上方，随快速设置进出、不抢焦点；可在设置 › 常规中关闭，Windows 10 上不可用。
- 首页设备管理可直接连接、断开设备，并显示每台设备的状态。
- 新的原创应用图标；“关于”中加入作者信息与 GitHub 主页。

### 改进

- 3D 模型在后台线程按显示尺寸解码并预取，不再卡顿；窗口最小化或隐藏到托盘时暂停播放。
- 音效页改为左右布局：左侧耳机端 EQ，右侧 BassWave 与空间音频；窗口较窄时自动上下排列。
- 同一副耳机断开重连后，未上报的电量显示上次读取的值。

### 修复

- 修复 Enco Free4 等型号关闭游戏模式时报“耳机拒绝了这项设置”：确认后等待耳机应用开关再判断。
- 修复导航栏折叠后页面内容偏右被裁掉。

## [0.4.0] - 2026-10-21

### 新增

- 支持 85 款 OPPO / 一加耳机：按型号配置提供降噪、EQ、自定义 EQ、手势、长按降噪循环、游戏模式、双设备连接、空间音频、BassWave、查找耳机、贴合度检测、提示音音量等设置；不在型号列表中的耳机提示“未识别的型号”（只读）。

### 改进

- 连接后按耳机上报的能力与固件版本调整可用设置（空间音频 V1/V2、游戏模式开关、自定义 EQ、固件开放的 EQ 预设）。
- 记住每副耳机上次上报的产品 ID、能力与固件版本，启动和重连时界面不再随连接过程变化。
- 重启后耳机尚未连接时也显示设备图片与模型。
- 连接时先读取产品 ID 并切换到对应型号，再读取全部设置。
- 单击托盘图标打开的小窗口直接获得焦点；从小窗口打开主窗口时主窗口切到前台。

### 修复

- 连接弹窗：点关闭按钮只关闭弹窗，不再误打开主窗口；动画按显示器刷新率逐帧进行。

## [0.3.0] - 2026-10-21

### 新增

- 设备图片、连接动画和模型按型号与颜色后台下载并缓存，后续连接自动复用；离线或更新失败时继续使用已有文件。

### 修复

- 修正旋转模型的帧释放方式，避免拖拽、调整窗口或切换页面时访问已释放的资源。

### 移除

- 移除素材管理界面、本地素材导入和安装包素材收集流程。

## [0.2.0] - 未发布

### 新增

- Enco X4 全部功能默认可用：游戏模式、双设备连接、左右耳手势与通话手势、长捏噪声控制循环、点头 / 摇头接听、查找耳机、贴合度检测、提示音音量、BassWave、空间音频、自定义 EQ、入睡暂停、Swift Pair、快捷语音指令。
- 应答耳机主动发起的请求（时间、能力等）。
- Probe `monitor` 结束时输出读取到的全部功能状态。

### 改进

- 取消“实验性功能”开关：所有功能都在耳机确认后才显示新状态。
- 未知 OPPO 型号默认显示电量、充电与固件信息（只读）。

### 修复

- 修复 X4 左右耳分别上报的通话手势读取与确认。

## [0.1.0] - 未发布

### 新增

- WinUI 3 原生应用：主页、音效、控制、设备、设置五个页面；Mica 主窗口；浅色 / 深色 / 跟随系统；简体中文与英文。
- 托盘常驻：左键快捷面板（电量 + 降噪），右键菜单（降噪切换、连接弹窗开关、设置、退出）。
- 连接弹窗：不抢焦点、悬停暂停、点击打开主页、全屏时不打扰、尊重“减少动画”。
- OPPO Enco X4 支持（真机验证）：电量与充电状态、佩戴 / 出入盒、降噪全部模式与档位、触控 / 手机切换同步、固件信息。
- 确认式命令：写入 → 确认 → 回读，失败回滚；未验证型号只读。
- 自动重连、睡眠唤醒恢复、单实例、`--background` / `--exit` 启动参数。
- 低电量通知、充电盒“上次读取”缓存。
- 结构化日志（地址脱敏）、诊断包导出。
- `EncoDeck.Probe` 诊断工具。
- Inno Setup 安装包；GitHub Actions 构建、测试与发布。

[1.9.0]: https://github.com/TIANLI0/EncoDeck/releases/tag/v1.9.0
[1.8.0]: https://github.com/TIANLI0/EncoDeck/releases/tag/v1.8.0
[1.7.0]: https://github.com/TIANLI0/EncoDeck/releases/tag/v1.7.0
[1.5.0]: https://github.com/TIANLI0/EncoDeck/releases/tag/v1.5.0
[1.4.0]: https://github.com/TIANLI0/EncoDeck/releases/tag/v1.4.0

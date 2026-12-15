# v1.3.2

* 修复部分手柄右侧四键识别错位的问题。改键预览和设置菜单会按游戏识别到的 PlayStation、Xbox 或 Switch Pro 手柄显示键名。
* 新版单项改键和解绑优先，留空时继承旧 CFG。旧版默认键位随手柄切换，自定义按钮编号保留原值。Steam Input 模拟 Xbox 时会显示 Xbox 键名。

* Fixed mismatched face buttons on some controllers. Binding previews and settings now show the PlayStation, Xbox or Switch Pro layout detected by the game.
* Per-action bindings and explicit unbinds take priority. Blank entries inherit the old CFG. Legacy defaults follow button positions across controllers, while custom button numbers stay unchanged. Steam Input in Xbox emulation mode shows Xbox labels.

# v1.3.1

* 修复游泳或水上冲刺时读取同一场景的陆地存点，角色被拉回水面的问题。已有存点无需重新保存。
* Fixed a bug that pulled you back to the water when teleporting to land in the same room while swimming or dashing through water. Existing locations still work.

# v1.3.0

* 重做传送面板，分开显示快捷栏和「我的位置」。按 F6 或 L3 + R3 打开，保留 Ctrl + 反引号。
* 在 Esc 菜单的「传送设置」中直接改键，调整图钉、音效和日志。沿用旧配置，单项改键互不影响。
* 已解锁地图显示 1–5 号快捷位。图钉随地图淡入、裁切和合并，缩放时避免重复显示。
* 保留旧坐标格式，增加写入校验、备份和只读保护。清空前需确认。死亡、重生或切图中断时取消过期定位。

* Open the redesigned panel with F6, L3 + R3 or the original Ctrl + backquote. Quick slots and My locations have separate tabs.
* Rebind keyboard and gamepad controls and adjust pins, sounds and logging in Teleport settings from the pause menu. Existing bindings carry over.
* See quick slots 1–5 on unlocked maps. Pins follow map fades and borders, group when close together and avoid duplicates during zoom.
* Keep existing locations with validated writes, backups and read-only protection. Clearing requires confirmation. Death, respawn and interrupted transitions cancel stale position changes.

# v1.2.2
* 在特定剧情场景中禁止使用传送功能
* Teleport disabled in certain cutscene scenarios

# v1.2.1
* 修复存档时间戳显示问题
* Fixed save timestamp display issues

# v1.2.0
* 新增传送UI界面功能！按下 `Ctrl + ` ` 键（位于数字键1左边，ESC键下面，同时也是波浪号~键）打开可视化传送界面
* 支持无限存档槽，可在UI内随意存档、读档、删除、覆盖、传送椅子、重置坐标、安全重生等所有功能
* Added Teleport UI Interface! Press `Ctrl + ` ` key (located to the left of number key 1, below the ESC key, also the tilde ~ key) to open visual teleport interface
* Unlimited save slots support, all functions available in UI: save, load, delete, overwrite, bench teleport, reset coordinates, safe respawn, and more

# v1.1.3
* 修复椅子传送卡进地板的问题，传送到椅子时自动添加安全偏移，提升传送体验
* Fixed bench teleport stuck in ground issue, automatically applies safe offset when teleporting to bench, improved teleport experience

# v1.1.2
* 优化传送等待机制，提升稳定性，减少角色传送后在屏幕外、摄像头不跟随等传送BUG发生几率
* Optimized teleport waiting mechanism, improved stability, reduced occurrence probability of teleport bugs like hero out of screen or camera not following

# v1.1.1
* 优化了安全重生的功能
* Improved safe respawn functionality

# v1.1.0
* 新增安全状态检查功能，防止在角色死亡、坐椅子、重生时进行保存和传送操作，避免卡BUG
* Added safety state checks to prevent save and teleport operations during death, sitting on bench, or respawning to avoid bugs

# v1.0.6
* 修复手柄摇杆误触发问题，新增完整的手柄按键自定义功能，详见README按键映射表
* Fixed gamepad joystick false trigger issues, added complete gamepad key customization, see README key mapping table

# v1.0.5
* 新增紧急传送功能 (Alt+减号 或 LB+RB+X)，用于存档丢失导致困死场景的紧急救援
* 新增紧急返回主菜单功能 (Ctrl+F9)，解决角色失控（如飞起来并且无法呼出菜单只能强制关闭游戏）的问题
* 新增椅子传送功能 (Alt+7 或 LB+RB+B)，可直接传送到最后的重生点椅子
* Added emergency teleport function (Alt+minus or LB+RB+X) for emergency rescue when save data is lost causing stuck in scenes
* Added emergency return to main menu function (Ctrl+F9) to solve character out of control issues (such as flying and unable to open menu, forcing game closure)
* Added bench teleport function (Alt+7 or LB+RB+B) to directly teleport to last respawn point

# v1.0.41
* 优化README文档样式和结构
* Optimized README documentation style and structure

# v1.0.4
* 新增音效音量配置选项 (0.0-1.0，0为关闭)
* Added audio volume configuration option (0.0-1.0, 0 to disable)

# v1.0.3
* 新增存档音效反馈功能
* 新增彩蛋音效配置选项 (默认/特殊音效切换)
* Added save sound effect feedback
* Added easter egg audio configuration option (default/special sound toggle

# v1.0.2
* 修复暂停传送的BUG
* Fixed pause teleport bug

# v1.0.1
* 新增手柄支持功能
* 新增按键配置功能
* 新增持续化保存功能
* 新增安全重生到入口功能（循环）
* 新增重置所有坐标功能
* Added gamepad support
* Added key configuration
* Added persistent save functionality
* Added safe respawn to entry points (cycling)
* Added reset all coordinates functionality

# v1.0.0
* 初始版本
* Initial release

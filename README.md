# 给 Gaea 3 做了个中文插件：不动一个字节，把界面变中文 [QuadSpinner Gaea 3.0 中文补丁]
## 起因

前段时间装上了 QuadSpinner Gaea 3，想拿它做地形。软件确实强，但打开第一眼就是满屏英文：菜单、选项页、对话框，还有一百多个节点名。

翻了官网和论坛才知道：Gaea 3 的本地化还挂在 roadmap 上，当前这个 3.0.0.2820 公测版**根本没有中文**。设置里没有语言项，`zh-Hans` 目录下只有第三方停靠库的资源，跟主界面无关。

于是决定自己动手。

<img width="1936" height="1096" alt="预览-主界面" src="https://github.com/user-attachments/assets/a2a67088-5d0a-4433-9573-0dd94aac4d5e" />

## 先搞清楚它为什么难搞

拆开看才知道，Gaea 的界面不是"外挂语言包"的结构：

- 所有界面文本写死在 `Gaea.dll` 内嵌的 `Gaea.g.resources` 里，157 个 `.baml`；
- 没有卫星程序集，也没有语言切换入口，检索所有 BAML 都找不到 `Language` 字样；
- 主程序是 net10.0 的 WPF 应用，硬改 DLL 就等于自毁数字签名，升级一次白干。

常规三条路：等官方、做中英对照速查表、硬改程序打补丁。前两条治标，第三条风险大且不可逆。

最后走了第四条路：**启动钩子**。

## 用 DOTNET_STARTUP_HOOKS 把翻译塞进进程

.NET 有个冷门机制：设置环境变量 `DOTNET_STARTUP_HOOKS` 指向一个 DLL，运行时会在主程序 `Main` 之前加载它。这就等于在 Gaea 还没画出第一个像素时，我们已经站在它进程里了。

流程是这样的：

1. 启动器设置环境变量，再拉起 `Gaea.exe`；
2. 钩子加载后确认宿主是 Gaea（避免影响 `Gaea.Swarm` 等子进程），读两份 JSON 词库；
3. 注册 WPF 的 `Loaded` 类处理器，同时用一个 900 毫秒的 `DispatcherTimer` 扫可视树，兜住"绑定晚到"的文本；
4. 命中的控件按类型分别处理：`TextBlock`、`AccessText`、`Window.Title`、`Header`、`Content`、`ToolTip`；
5. 匹配链依次是：精确 → 去首尾空白 → 摘掉菜单下划线 → 去省略号 → 忽略大小写 → 动态前后缀 → 节点名表。

**关键好处：一个 Gaea 文件都没改。** 官方签名、文件哈希全都不动，卸载就是删掉几个文件。
<img width="352" height="540" alt="预览-节点列表" src="https://github.com/user-attachments/assets/3d0447b9-77f5-43ab-b3bd-d6f979fe6969" />

<img width="1920" height="1080" alt="预览-文件菜单" src="https://github.com/user-attachments/assets/057d8e52-1373-4b86-b472-cd87b5b32fe6" />

# 可以拖动
<img width="251" height="281" alt="image" src="https://github.com/user-attachments/assets/c2816f2f-67a1-4699-ba0e-d9a26e8bf845" />

<img width="276" height="206" alt="预览-右键菜单" src="https://github.com/user-attachments/assets/f8519696-cbfc-47a3-bee9-c839406bb4e0" />


# PCL-BA

PCL-BA 是一个由社区维护的 Minecraft Java 版启动器修改项目，基于 Plain Craft Launcher 的公开源码进行独立二次开发。PCL-BA 与 Plain Craft Launcher 官方项目没有隶属、授权或商业合作关系。

## 项目内容

- Minecraft Java 版实例管理与启动
- 版本、模组和整合包下载
- 面向 PCL-BA 的界面调整
- 基于 EasyTier 的联机房间功能
- 可由社区提交的联机节点列表

## 构建

项目使用 Visual Basic .NET 和 WPF，目标框架为 .NET Framework 4.8。解决方案入口是 `Plain Craft Launcher 2.sln`，主项目位于 `Plain Craft Launcher 2` 目录。

构建产物名称为 `PCL-BA.exe`。

## 联机节点

共享节点存储在 [`link-nodes.json`](link-nodes.json)，每条记录包含节点名称、贡献者和地址。提交节点前请确认你有权提供该地址，并确保节点长期可用。节点地址可能看到连接 IP，也可能中继游戏流量。

```json
[
  {
    "name": "节点名称",
    "contributor": "GitHub 用户名",
    "address": "tcp://example.com:11010"
  }
]
```

## 来源与许可

PCL-BA 新增的代码、界面修改、联机功能和项目文档按 Apache License 2.0 发布，完整文本见 [`LICENSE`](LICENSE)。

本项目也包含基于 Plain Craft Launcher 源码的继承内容。原项目的分发许可和合理使用指南保存在 [`LICENCE`](LICENCE)，这些内容仍受原许可约束，不能仅凭本仓库的 Apache-2.0 声明重新授权。第三方组件的许可证文件保留在各自目录中，包括 `MeloongCore/LICENSE.txt`。

## 贡献

欢迎通过 Pull Request 提交代码、文档或联机节点。提交内容应说明来源，并避免添加没有分发权限的资源、密钥、个人数据或第三方专有文件。

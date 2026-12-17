# PaneTime · 开发路线图 / Roadmap

以下是讨论方向，按验证结果调整，不承诺发布日期。These are proposals, not release commitments.

| 优先级 / Priority | 方向 / Focus | 验收目标 / Success criteria |
| --- | --- | --- |
| 近期 / Next | 数据安全 / Data safety | 用合成记录验证跨版本升级、备份损坏与恢复失败后的原数据完整性。Test migration and failed restores without losing records. |
| 近期 / Next | 轻量化 / Resource use | 在相同硬件上比较托盘空闲、小组件和面板打开时的 CPU、私有内存和唤醒次数。Compare tray, widget and dashboard under the same workload. |
| 后续 / Later | 可访问性 / Accessibility | 键盘可完成常用操作，检查双语界面在 125% 和 150% 缩放下的截断。Check keyboard navigation and scaling in both languages. |
| 后续 / Later | 安装体验 / Installation | 在干净的 Windows 环境验证安装、升级和卸载后记录保留。Verify clean install, upgrades and data retention on uninstall. |

从 [新手任务 / Good first issues](https://github.com/lsaac335/windows-screen-time-open-source/labels/good%20first%20issue) 开始。大改动请先[提交提案 / Propose a change](https://github.com/lsaac335/windows-screen-time-open-source/issues/new/choose)，说明用途、隐私和资源开销。参阅 [Contributing](CONTRIBUTING.md)。

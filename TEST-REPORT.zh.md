# 兼容补丁测试报告 · 0.1.0-beta.3

**可以在独立测试档试玩。尚未在 Windows 或真实游戏中运行，不能保证每个剧情都能触发。** 本次测试没有打开玩家存档，未修改两个原模组文件。补丁安装方法见随包说明。

## 修复和复现结果

| 场景 | beta.3 的模拟结果 |
|---|---|
| 婚后主线前、进行中、完成后 | 三个阶段都能取得配偶，普通互动不再等待主线结束。事件、早晨短时间窗、待播台词、临时消息和已识别的跟进话题会让婚姻大修暂时让路。 |
| 保护期内送纪念日礼物 | 游戏送礼执行一次，婚姻大修记账，当天结算后清除标记。普通日再送没有额外的 200 点奖励。 |
| 委托、纪念日同日遇到跟进话题 | 临时任务在日终移除。模拟连续过夜后未出现旧版的 140 点追扣。普通且未受保护的过期委托仍按上游规则扣 40 点。 |
| 生日、结婚周年、吃醋、旧惩罚同日发生 | 生日礼物发一次，早晨优先时段不弹窗，之后两个一次性提示依次显示。普通吃醋扣分仍生效。 |
| 旧档待执行的强制分手 | 未执行的出轨惩罚和低好感计数已取消。模拟替换配偶后未继承旧惩罚。其他配偶新产生的惩罚仍按上游处理。未走完真实离婚、再婚过程。 |
| 默认禁用冰箱喂食 | 两个供餐入口均让路，按上游已进食基准处理旧饥饿状态。生病仍能发生，并恢复婚姻大修改动前的当日行程开关。 |
| 强制分手与警告 | 阻止婚姻大修自动离婚、出轨及相应强制分手入口。保留日终警告流程。没有拦截游戏主动离婚接口。 |
| 争吵与和解 | 事件中不抢占画面，普通晚上可触发争吵。三组选择各自保留，负面回答仍会要求和解，合适礼物可以结束和解状态。 |
| 文本与奖励 | 四档晨间问候、吃醋和蜜月各连续抽取 100 次，整轮内没有重复，跨轮相邻也没有重复。核对了信件、梦境、玩笑、生日、委托、技能、纪念日等入口。委托物品、编号、奖励、和解礼物类别保持原值。 |
| 版本、方法和卸载 | 非支持版本、缺失绑定、错误参数顺序的测试通过。解除自身 Harmony 钩子后上游互动仍在。 |

**修复时发现的运行时差异**　优化后的 .NET 可能把婚姻大修的短方法直接并入调用方。只拦截修改好感的方法时，曾复现扣分越过剧情门槛。现在也在婚姻大修的调用点检查扣分。游戏自身和其他模组的好感入口保持原样。没有要求玩家修改 .NET 环境变量。

## 证据和范围

- 基线为[原补丁 73da320](https://github.com/sasha-lin/vampire-marriage-compat/tree/73da320091e9886e5c4934f66a8728bfbfd5f8d1)、[婚姻大修 f9e2f0e](https://github.com/TitanmasterRy/MarriageOverhaul/tree/f9e2f0e2673acce93cf616b44bb67e04dfbc647d) 的 1.7.4 源码、本机完整吸血鬼 1.0.4 ZIP 和 [SMAPI 4.5.2](https://github.com/Pathoschild/SMAPI/releases/tag/4.5.2)。核对了吸血鬼两份清单、代码 DLL 的 Harmony 入口、事件条件、7 个显式会话话题、由游戏生成的相关跟进键和 3 件礼物。另用[公开的 1.6 代码参考](https://github.com/Dannode36/StardewValleyDecompiled)交叉检查部分游戏成员，无法代替实际游戏版本。
- Apple Silicon Mac，x64 .NET SDK 6.0.428，运行时 6.0.36。分别用 Linux 与 Windows 安装包里的 SMAPI 引用构建，补丁均 0 错误、0 警告。101 个方法的签名与 IL 指令文本一致。安装包选用 Windows 引用构建版。
- 仓库测试共 **85 项**。使用替身游戏、替身婚姻大修和实际 Harmony。完整方法较短的测试替身对关键入口禁止内联，另用完整上游方法验证。源码包中的 test-output.txt 包含结果摘要及断言记录。
- 仓库外另做 **50 项**组合测试。从婚姻大修源码抽取交互前后置、异常收尾、礼物口味、每日开始与结束、纪念日、生日、委托、情绪、吃醋、争吵、和解、分手等真实方法及文本类。游戏对象、SMAPI 事件、部分分发和物品发放仍使用替身。先将补丁源码与这些方法一起编译，再将游戏替身、SMAPI 替身、上游方法拆成独立 DLL，直接加载待安装的补丁 DLL 复测同一组 50 项。两种形式都通过。安装 DLL 另加 1 项检查，对接婚姻大修各个文本入口，确认每种语言均能取到全部 154 个适配字段，包括三条心情低落时的开场白、分支选项和填入参数后的文本。临时测试工程有空值注解及未使用事件警告，不随包分发。
- 上述三套运行方式均交叉测试了中文、英文和 .NET 分层编译开启、关闭四种组合。**85 项仓库测试、50 项源码组合测试、51 项安装 DLL 测试全部通过**，同一测试重复运行不另计。两种语言各有 154 个台词及其他文本字段和 6 个配置字段。键名、占位符及换行标记已核对。各有 73 个字段使用对话分段标记。这里核对的是方法返回值，未在游戏里逐条查看分段、旁白、表情或排版。
- 安装 DLL 的 SHA-256 为 `96c64c9d7a2a319c13c1bb442722cc3b8beca4012c72260cc119c31384ab239f`。ZIP 只含补丁 DLL、manifest、两份语言文件及两份说明。

## 尚需真实游戏验证

1. 未使用实际 Marriage Overhaul 发行 DLL 或游戏程序，不能证明 SMAPI 在你的电脑上一定能完成加载。先确认日志有 beta.3 的 active 提示，读档后再用 vsmc_status 检查。
2. 没有实际播放剧情、亲吻动画或验证全天行程、冰箱库存、存档序列化和跨版本组合。原作者的开关、互斥选择、前置事件、天气、日期和地点仍决定能否触发。已有存档缺失的剧情标记不会补写。
3. 延后显示的内容只保留在内存中。未显示就退出、换档或换配偶可能丢失。婚姻大修过夜清理的普通问候不会无限顺延。旧版已经结算的扣分、已错过的事件、旧信件和已经安排的游戏离婚不会回滚。
4. 适配针对单人、塞巴斯蒂安为当前配偶。联机、多配偶和其他互动模组未验证。补丁不直接写存档或事件记录。对婚姻大修运行状态的调整会随它正常保存，卸载不能撤销。务必在测试前保留完整备份。

## 主要命令

先按 BUILD.md 准备编译和测试引用。以下为在工作目录执行的等价命令，base 指向工作目录。probe 与 finalprobe 是仅本次使用的外部测试工程，不随源码包提供。

```sh
(cd repo && ./build.sh "$base/refs")
dotnet build repo/src -t:Rebuild -c Release -p:ReferenceDir="$base/win" -warnaserror
dotnet build repo/tests -c Release -p:ReferenceDir="$base/testrefs" -warnaserror
dotnet build probe/tests -c Release -p:ReferenceDir="$base/testrefs"
dotnet build finalprobe/Runner -m:1 -c Release -p:UseSharedCompilation=false
for lang in zh default; do
  for mode in 0 1; do
    LANG_TEST="$lang" DOTNET_TieredCompilation="$mode" dotnet repo/tests/bin/Release/net6.0/MarriageOverhaul.dll
    LANG_TEST="$lang" DOTNET_TieredCompilation="$mode" dotnet probe/tests/bin/Release/net6.0/MarriageOverhaul.dll
    LANG_TEST="$lang" DOTNET_TieredCompilation="$mode" dotnet finalprobe/Runner/bin/Release/net6.0/Runner.dll
  done
done
```

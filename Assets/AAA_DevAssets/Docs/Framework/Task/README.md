# Task 模块使用手册

[文档导航](../../README.md) · [框架模块](../README.md)

任务采用 HexaAway 的每日轮换规则。SO 任务池每天选一套任务，同日重启和设备日期回拨沿用仍在池中的已选组。池里至少有两组时，次日选组会排除上一组。任务自动开始，达成后一次性结算配置积分。积分达到礼盒门槛后可领取，领取不扣积分。

## 配置与接入

在 `Modules/Task/ScriptableObjects/` 下，`Pools` 存放任务池，`Groups` 存放轮换组，`Tasks` 存放单条任务。启用时可直接把 `Pools/TaskSOProvider` 绑定给启动场景中的 `TaskComponent`。

1. 用 `Tasks/TaskDataSO` 创建任务，填写唯一 ID、条件和 `完成积分`。同一组内的前置任务必须存在且无环。
2. 用 `GF/Common/Tasks/Group` 创建多套 `TaskGroupSO`，按展示顺序引用 Daily 任务。用 `GF/Common/Tasks/Pool` 创建任务池，把任务组加到 `taskGroups`。模板的可选任务池附有消除、通关和使用道具三组配置，沿用原任务 ID、要求数量、前置关系和奖励数值。
3. 需要启用时，在 `GameLauncher` 场景挂载 `TaskComponent`，为 ScriptableObject 模式指定任务池。预加载结束后组件初始化。任务进度使用已注册主玩法及公共 `TaskUnlockLevel` 判断是否开放。通关、消除和道具使用分别通过对应的 GF 事件上报。玩法也可以通过 `TaskComponent.BroadcastEvent` 上报条件识别的事实。
4. 需要积分礼盒时，在现有 `RewardDataBaseSO` 中填写 `TaskRewardDataList` 和 `TaskRewardPoints`。默认两列为空。两列按序对应，门槛为严格递增的正数。项目可以从 `TaskComponent.Daily` 查询积分和档位，并调用 `ClaimChest(index, out reason)`。礼盒中金币和道具沿用奖励目录及子游戏接收器，整批通过校验后发放。
5. JSON 和 Remote 接收一套任务配置。每个任务用 `rewardPoints` 表示完成积分。需要自定义轮换时，宿主可注入实现 `ITaskDailyDataProvider` 的 `CustomProvider`。模板的启动场景默认保持任务组件未挂载。

## 任务页

任务组件完成初始化且主玩法达到解锁关卡后，首页显示「每日任务」。页面展示当前积分、任务状态和配置的积分礼盒，通过 `TaskComponent.Daily` 领取，关闭页面时解除订阅。页面以 `UIForm` 112 注册，`Module=Task`。页面脚本在 `Modules/Task/Scripts/UI/Panels`，Prefab 在 `Modules/Task/UI/Panels`。

页面复用 HexaAway 的布局、礼盒和任务卡片表现，素材与条目 Prefab 保存在 Task 模块内。礼盒未达门槛或已领取时，点击可预览奖励；达到门槛时点击领取。顶部显示每日刷新倒计时，任务列表可滚动。

## 存档

任务组、日期、进度、积分和礼盒记录使用 `task_progress` 同一份快照。任务积分写入后才通知。礼盒批次使用当前任务周期和档位生成固定回执 ID，中断后同一档位可以凭回执补记领取状态。旧版无任务组归属的记录从新周期开始，旧经验不会折算成存档积分。

实现入口 [TaskComponent](../../../../GameMain/Modules/Task/Scripts/Runtime/TaskComponent.cs) · [TaskSOProvider](../../../../GameMain/Modules/Task/Scripts/Providers/TaskSOProvider.cs) · [DailyTaskService](../../../../GameMain/Modules/Task/Scripts/Runtime/DailyTaskService.cs)。

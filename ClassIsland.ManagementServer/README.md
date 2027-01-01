# ClassIsland 自托管集控服务（实验性）

这是 `my-classisland` 分支自己实现的轻量级集控管理，不依赖上游未发布的集控服务端，也不使用上游的 gRPC 协议。

## 功能

- 管理员令牌登录的网页管理后台
- 组织名称、一次性加入令牌（Enrollment Token）
- 设备使用加入令牌注册，成功后获得独立设备令牌
- 设备每 15 秒心跳，管理后台显示在线状态（45 秒内有心跳视为在线）、版本、班级标识和最后地址
- 发布限制策略：禁止编辑设置、档案、课表/时间表/科目、禁止调试菜单、禁止退出集控等
- 发布受管 JSON 资源：`defaultSettings`、`components`、`classPlan`、`timeLayout`、`subjects`
- 向单台设备排队下发：重载配置、重启应用、发送通知
- 管理操作与设备加入记录审计日志（最近 500 条，后台展示 100 条）
- 服务端状态持久化到 `--data-dir` 下的 `state.json`，使用临时文件原子替换

## 启动

需要 .NET 8 SDK 或运行时（项目引用 `ClassIsland.Shared`，首次构建需要还原仓库依赖）。

```powershell
dotnet run --project ClassIsland.ManagementServer -c Release -- `
  --urls http://0.0.0.0:5199 `
  --data-dir D:\ClassIslandManagementData
```

也可以发布为独立目录：

```powershell
dotnet publish ClassIsland.ManagementServer -c Release -r win-x64 --self-contained true `
  -o out\ManagementServer
out\ManagementServer\ClassIsland.ManagementServer.exe --urls http://0.0.0.0:5199 --data-dir D:\ClassIslandManagementData
```

首次启动会在数据目录生成：

- `admin.token`：管理后台登录令牌。启动日志也会打印，请妥善保管。
- `state.json`：组织、加入令牌、策略、资源、设备、命令和审计数据。

浏览器打开 `http://服务器地址:5199`，输入 `admin.token` 内容登录。

## 客户端加入

1. 管理后台点击“下载客户端加入配置”，得到 `ManagementPreset.json`。
2. 客户端打开“应用设置 → 集控 → 加入管理”，选择该文件，可按需填写班级/ID。
3. 点击“连接”，确认组织名称后客户端会重启。
4. 重启后设备开始心跳；管理后台“已加入设备”中变为在线。

也可以把下载的 `ManagementPreset.json` 直接放在客户端程序目录下，加入对话框会自动读取。

客户端新增的 `ManagementServerKind.SelfHosted`（数值 2）连接使用：

- `selfHostedServerUrl`：服务器根地址，如 `http://192.168.1.10:5199`
- `enrollmentToken`：一次性加入令牌
- `clientToken`：注册成功后由客户端自动保存的设备令牌

客户端心跳和令牌会保存在本地集控配置目录。每台设备应各自注册，不要复制同一份已注册配置到多台机器。

## 受管资源说明

后台上传的资源都是原始 JSON，服务端只校验它是合法 JSON 对象：

- `defaultSettings`：整份 ClassIsland `Settings.json` 对象，会在首次配置加载时替换默认设置，风险较高，请先在测试机验证并备份。
- `components`：受管组件配置（`ComponentProfile` JSON）。
- `classPlan` / `timeLayout` / `subjects`：受管档案片段（`Profile` JSON，含对应字典）。
- 留空并发布表示清空该资源；版本号仍会递增并通知设备重载。

限制策略由后台开关编辑，客户端拉取后由现有 `ManagementPolicy` 逻辑执行。

## 安全注意事项

- 当前实现面向**可信校园局域网**，服务本身只监听 HTTP；不要直接把 5199 端口暴露到公网。
- 如果必须跨公网/不可信网络访问，请放在 HTTPS 反向代理（如 Caddy/Nginx）后，并在客户端使用 `https://` 地址。
- 管理员令牌、设备令牌、加入令牌在数据目录/客户端配置中是明文存储的，请限制文件权限并纳入备份保护。
- 加入令牌可以注册设备；泄露后请吊销设备并更换数据目录/重新部署令牌。
- 远程重启、通知、整份默认设置下发会真实影响教室电脑，请先在测试设备上验证。

## 当前 MVP 限制

- 单节点 JSON 文件存储，无数据库、无集群和高可用
- 仅一个管理员令牌，没有多管理员/RBAC
- 设备分组、批量按班级下发、定时发布、离线策略回滚尚未实现
- 图像化管理档案与设置编辑器尚未实现，受管资源以 JSON 方式维护
- 心跳 15 秒一次、在线阈值 45 秒；客户端自带 3 次请求重试与离线配置缓存
- 审计以管理端操作为主，尚未完整上报客户端本地审计事件
- 仅 Windows 客户端完成构建和联调；其他平台未验证

## API 摘要

客户端（注册除外需要 `X-ClassIsland-Client`）：

- `POST /api/client/enroll`
- `GET /api/client/manifest`
- `GET /api/client/resources/{name}`
- `POST /api/client/heartbeat`

管理端（需要 `X-Admin-Token` 或 `Authorization: Bearer`）：

- `GET /api/admin/state`
- `PUT /api/admin/organization`
- `PUT /api/admin/policy`
- `PUT /api/admin/resources/{name}`
- `POST /api/admin/devices/{id}/commands`
- `DELETE /api/admin/devices/{id}`（吊销设备）
- `GET /api/admin/join-config`

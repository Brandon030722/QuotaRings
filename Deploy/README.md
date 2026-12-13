# Quota Rings 下载站

网站源码在 `Website/`。构建器只复制公开页面与指定类型的资源，另从已发布版本添加七份下载文件和一份 SHA-256 清单，输出至 `.build/site/`。无需数据库、独立后端、手机配对密钥或第三方前端资源。

## 构建与预览

在项目根目录操作。先将 GitHub v1.6.8 正式版的八个文件放入 `.build/v1.6.8/`。已有发布文件时可以跳过下载。

```sh
gh release download v1.6.8 --repo Brandon030722/QuotaRings --dir .build/v1.6.8 --skip-existing
node Tests/site-package.mjs
node Tools/build-site.mjs
python3 Tests/site-delivery.py --offline
python3 -m http.server 8164 --bind 127.0.0.1 --directory .build/site
```

预览地址为 <http://127.0.0.1:8164/>。使用浏览器检查左右贴边、拉开还原、上下横排、四个圆环、按天查看用量与金额、切换任务提醒和隐藏标题、手机端导航和安装说明。示例数据由浏览器本地生成。构建器固定了这版校验清单的摘要，安装包与清单被同时改动也会拒绝构建。

## 发布与回退

- 仅发布构建目录内的文件。主站和下载站分目录、分域名。网关内使用 `quotarings.caddy`，通过已有的站点内导入机制加载。配置保存于独立的 `conf.d` 片段，保留主配置和其他域名路由。
- 站点只允许 GET 和 HEAD。版本化的安装文件可长期缓存，下载强制作为附件，首页和版本清单每次重新验证。本次 Mac 为 1.6.8，Windows 为 1.6.8.0。Android 沿用 1.6.3，iPhone 的完整脚本包和独立脚本沿用 1.6.2 的原始文件。全部下载统一放在 `/downloads/v1.6.8/`。
- 每次部署创建独立版本目录，验证文件摘要后切换 `current` 软链接，保留上一个版本。首次接入先对完整的 Caddy 配置执行校验，热加载后检查同机现有站点。首次接入失败时移出本项目的独立配置片段并重新校验、热加载。后续仅替换静态资源时，将软链接切回上个版本即可回退。
- 上线检查运行 `python3 Tests/site-delivery.py`。DNS 未生效前可附加 `--connect-to <HTTPS入口主机名>`，保持原站域名、Host、SNI 与证书校验。此方式只能确认入口可用，仍须在 DNS 生效后验证正常访问。
- 更新正式版本时，同步修订构建器里的标签、已独立核验的清单摘要和页面下载路径，更新包测试与各平台实际版本说明。构建器只生成本次版本目录。部署时在服务器上保留 `/downloads/v1.6.2/`、`/downloads/v1.6.3/` 和 `/downloads/v1.6.5/` 等历史路径，原有版本文件不得替换。

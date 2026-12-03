# Truy cập SFinance từ CRM — thiết kế, mã chuẩn bị và vận hành

Ngày cập nhật: **03/12/2026**. Trạng thái vận hành hiện tại là mục Nginx bên dưới. Người dùng đã xác nhận cho phép mọi IP mở gateway HTTPS, chỉ đăng nhập bằng tài khoản SFinance, và chấp thuận triển khai proxy cho cả website lẫn API. Các phần IIS/YARP và localhost phía sau ghi lại phương án chuẩn bị trước đây; không dùng chúng để bật thêm một gateway song song.

## Nginx Production hiện tại — website và API

- Gateway: `https://sfinance.smartbank.com.vn/`, HTTP chuyển sang HTTPS. Nginx tại `C:\nginx`, service `VietStarNginx`; máy thực tế là Windows Server 2022. IP public đầu ra đã kiểm tra: `115.79.5.244`. CRM là ứng dụng .NET Framework 4.8 trên IIS, độc lập với gateway; không thêm SSO hoặc lưu thông tin đăng nhập đối tác vào CRM.
- Website upstream cố định: `https://los-sale.sfinance.com.vn/`. API upstream cố định: `https://gateway-api-mobile.sfinance.com.vn/`. Tuyến `/__sfinance_api/` bỏ duy nhất prefix này trước khi chuyển tiếp, giữ method, query, body, Bearer Authorization và apiKey bản địa. Host/SNI đúng upstream; xác thực SSL và CA bundle được giữ bật. Origin, Referer và IP client được chuyển tiếp trung thực.
- Hai API client Ky trong JavaScript công khai sử dụng NextAuth để lấy Bearer token, không bật cross-origin cookies. Vì vậy riêng tuyến API bỏ Cookie request và ẩn Set-Cookie response, giữ đúng hành vi cookie-free ban đầu và tránh gửi session/CSRF cookie của giao diện sang API. Cookie trên tuyến website vẫn hoạt động như trước. Không ghi mật khẩu, token, apiKey, cookie, body, URI hoặc query vào log chẩn đoán.
- Nginx ánh xạ URL website và API gốc trong phản hồi website HTML/JavaScript/JSON/RSC/CSS phù hợp, không sửa response body của tuyến API hoặc binary. URL NextAuth trong JSON đăng xuất và form/metadata đăng nhập cũng được giữ trên gateway. Asset namespace `/__sfinance_assets_20261203_v1/_next/` được áp dụng cả HTML và webpack public path để các lazy chunk cũng tải bản mới. Phản hồi website được biến đổi dùng `private, no-store, max-age=0`, bỏ validator cũ; CSP/SRI và các kiểm soát bảo mật không bị vô hiệu hóa. Tab đã mở trước triển khai cần **Ctrl+F5** hoặc đóng rồi mở lại.
- Cấu hình trong source: `tools/nginx/sfinance/conf/`. Năm file được deploy vào `C:\nginx\conf\snippets\`: `sfinance-proxy.conf`, `sfinance-web-transport.conf`, `sfinance-response-rewrite.conf`, `sfinance-api-proxy.conf`, `sfinance-diagnostics.conf`. Main config và các server block/proxy HRM, CRM giữ nguyên. Log JSON `C:\nginx\logs\sfinance-diagnostics.log` có thêm nhãn cố định `web`, `asset`, `api`, status/upstream status, timing và CF-Ray đã kiểm tra định dạng.
- Giới hạn Nginx 100 MiB; WebSocket upgrade, streaming upload/download và các method HTTP được chuyển tiếp. Giới hạn và quy tắc nghiệp vụ phía SFinance vẫn do đối tác quyết định. Không cache API, không retry request nghiệp vụ, không thêm wildcard CORS hoặc làm giả header để vượt WAF.

Kiểm thử trước triển khai: TLS preview riêng tại loopback, ba trang HTML và 28 JavaScript trả 200, không còn API origin cũ trong các script được kiểm tra; webpack và hai API client dùng prefix mới. Mock nội bộ đạt 95 assertions cho method/query/body/header, cô lập cookie, redirect, upload/download binary và WebSocket handshake. Các kết quả mock không chứng minh quyền truy cập API nghiệp vụ thật hoặc SignalR sau đăng nhập.

Kiểm thử trên domain Production sau deploy cũng đạt: ba trang và 28 JavaScript trả 200, API origin cũ bằng 0, hai API client dùng prefix mới; ba CSS và logo PNG trả 200 với Content-Type đúng. HEAD ẩn danh API root trả 200, log xác nhận `route=api`, `upstream_status=200`, TLS 1.3 hợp lệ. Chứng cứ metadata tại `C:\nginx\reports\sfinance-api-20261203\`; service Running/Automatic, chỉ còn một master/một worker và các cổng test nội bộ đã đóng. **Ngày 03/12/2026, người dùng xác nhận đã tải được danh sách hồ sơ sau đăng nhập và refresh.** Đây là nghiệm thu từ phiên người dùng thật cho luồng danh sách hồ sơ; không suy rộng sang upload/download hoặc các luồng nghiệp vụ khác. Xác nhận được lưu tại `C:\nginx\reports\sfinance-api-20261203\user-acceptance.json`, không thu thập credential hoặc dữ liệu hồ sơ.

**Sửa đăng xuất ngày 03/12/2026:** nút đăng xuất của đối tác gọi NextAuth với `callbackUrl: "/login"`; POST `/api/auth/signout` trả HTTP 200 và URL điều hướng nằm trong JSON, nên `proxy_redirect` không xử lý được. Trước sửa, phiên kiểm tra ẩn danh riêng tái hiện URL `https://los-sale.sfinance.com.vn/login`. Hai quy tắc có giới hạn trong `sfinance-response-rewrite.conf` chuyển URL website có dấu `/` và origin đứng riêng trong chuỗi JSON về gateway; trường hợp callback bị NextAuth từ chối vẫn giữ hành vi fallback gốc. Không đổi CSRF, Cookie, Origin/Referer, kiểm tra TLS hoặc cấu hình tuyến API. Preview và Production đều đạt 12/12 kiểm tra bằng cookie ẩn danh chỉ giữ trong bộ nhớ: JSON đăng xuất trả `https://sfinance.smartbank.com.vn/login`, trang login 200, provider/form URL giữ trên gateway, fallback không thoát domain. Chỉ file response rewrite có hash thay đổi; HRM/CRM và cấu hình chung giữ nguyên. Chứng cứ trước/sau tại `C:\nginx\reports\sfinance-logout-20261203\`. Cần người dùng xác nhận thao tác đăng xuất/đăng nhập lại trong trình duyệt; không coi kiểm tra ẩn danh là kiểm thử hủy phiên đã xác thực.

Triển khai cấu hình từ root repository bằng PowerShell Administrator:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\nginx\sfinance\Deploy-SFinanceApiProxy.ps1
```

Script sao lưu toàn bộ `conf` trước khi thay đúng năm snippet, kiểm tra hash và `nginx -t`, rồi dùng SYSTEM reload helper hiện có. Readiness yêu cầu trang login 200 và asset namespace mới; có chờ tối đa 15 giây cho worker mới sau graceful reload, không chấp nhận response lỗi. Lỗi kiểm tra sẽ tự khôi phục năm snippet cũ và reload có kiểm tra. Bản đang hoạt động, gồm bản sửa đăng xuất, có manifest:

`C:\nginx\backups\sfinance-api-20261203-084345Z-a9649f3f\api-deployment-state.json`

Rollback đúng bản đang hoạt động:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\nginx\sfinance\Deploy-SFinanceApiProxy.ps1 -Rollback -BackupDirectory C:\nginx\backups\sfinance-api-20261203-084345Z-a9649f3f
```

Rollback từ chối ghi đè nếu năm file đã có chỉnh sửa mới hơn, kiểm tra hash bản sao, giữ nguyên shared config hiện tại và chạy `nginx -t` trước reload. Bản sao này khôi phục cấu hình API đã hoạt động trước sửa đăng xuất; lỗi thoát domain lúc đăng xuất sẽ xuất hiện lại. Sau rollback phải tải lại trang để bỏ JavaScript đang chạy từ phiên bản mới.

Nghiệm thu bằng phiên người dùng: Ctrl+F5, mở danh sách hồ sơ; F12 Network phải thấy request `https://sfinance.smartbank.com.vn/__sfinance_api/web/1.0/e/v1/application/search?...` thay vì gọi trực tiếp tên miền API gốc. Xác minh phản hồi JSON, phân trang/tìm kiếm, đăng xuất/đăng nhập lại, upload/download và các luồng cần dùng. Không gửi HAR, Cookie, Authorization, apiKey hoặc mật khẩu vào chat/log. Nếu còn lỗi, lấy nhãn route/status/CF-Ray/thời gian từ log để SFinance đối chiếu WAF hoặc chính sách API. Không coi HEAD ẩn danh trả 200 là xác nhận API nghiệp vụ đã hoạt động.

## Trạng thái chuẩn bị IIS/YARP ngày 02/12/2026 — lịch sử

- CRM Release tại `C:\Users\Administrator\Desktop\shbfiance` đã được kiểm tra SHA256 của 1.609 file trong đợt publish ngày 01/12. IIS site `smbfinace` tiếp tục chạy với các binding HTTP đang có, gồm `crm.smartbank.com.vn`; trang đăng nhập CRM trả HTTP 200. Không đổi binding, database, khóa mã hóa hoặc branding CRM trong lần chuẩn bị gateway này.
- DNS `sfinance.smartbank.com.vn` trỏ về `115.79.5.244`. Đã tạo riêng IIS site và app pool `sfinance-gateway`, root `C:\Users\Administrator\Desktop\sfinance-gateway`, binding `http *:80:sfinance.smartbank.com.vn`. Host này được tách khỏi binding mặc định của CRM. App pool dùng No Managed Code, quyền read/execute cho đúng pool; tắt IIS access logging và failed request tracing của site gateway.
- Gói Release mới ở `.verification/publish/sfinance-smartbank-20261202-101551`, môi trường Production, không có JSON Development. **`app_offline.htm` được giữ nguyên**: HTTP root và `/login?returnUrl=%2Flist-all` trả trang chờ **503**, không có form đăng nhập CRM, không đặt cookie và không forward sang đối tác. Không xóa trang chờ chỉ để bật gateway.
- `PublicOrigin`/`GatewayOrigin` đã đặt thành `https://sfinance.smartbank.com.vn/`; `AllowedClientNetworks=["115.79.5.244/32"]`. Hai cờ approval/whitelist ghi nhận xác nhận của người dùng. `Enabled=false`, local facade tắt, compatibility/network-boundary/cookie review chưa được đánh dấu đạt. Production CRM giữ `AccessMode=Disabled`. Phạm vi CIDR trên chưa được kiểm tra qua kết nối HTTPS thật vào IIS.
- Chưa có chứng thư SSL cho hostname này và chưa có binding 443. Runtime toàn hệ thống đang có ASP.NET Core 6/7/8, cần Hosting Bundle .NET 10 phù hợp trước khi chạy ứng dụng gateway trong IIS; SDK portable dùng để build không thay thế việc chuẩn bị hosting. Chưa cài runtime hoặc khởi động lại dịch vụ IIS toàn máy.
- Kiểm tra kết nối lúc **10:12:16 ngày 02/12/2026 (Việt Nam)**: IP đầu ra `115.79.5.244`, kiểm tra TLS tới đối tác hợp lệ, GET login vẫn HTTP **403**, `CF-Ray: a6374c632eb41fa9-HKG`. Báo cáo `.verification/sfinance-smartbank-connectivity.json` không chứa giá trị cookie/token. Cần đối tác đối chiếu request để xác định nguyên nhân; chưa kết luận whitelist sai hoặc khẳng định tương thích reverse proxy.
- Gateway build Release: 0 lỗi/0 warning; **84 kiểm tra gateway** và **37 kiểm tra truy cập từ CRM** đạt. Đã bổ sung chặn cookie `VietStar.RememberedLogin` để không chuyển thông tin ghi nhớ đăng nhập CRM sang đối tác. Các kiểm tra dùng transport giả; chưa thử đăng nhập, upload/download hoặc nghiệp vụ đối tác bằng tài khoản thật.
- Manifest: `.verification/sfinance-smartbank-publish.json`, `.verification/sfinance-smartbank-deployment.json`; HTTP checks: `.verification/sfinance-smartbank-http-checks.json`. IIS backup: `SFinanceSmartBank-20261202-101744`; bản sao JSON Production CRM nằm tại `.verification/deploy-backups/sfinance-smartbank-20261202-101744/crm-appsettings.Production.json`.

## Trạng thái đang chạy trên máy local

- Điểm vào đang chạy: **`http://localhost:5055/sfinance/login?returnUrl=%2Flist-all`**. Kestrel giữ cổng 5055 và chuyển riêng `/sfinance/*` sang đối tác; các route CRM được chuyển tới IIS Express ở `127.0.0.1:5056`. URL không đổi sang hostname gateway khi dùng điểm vào này.
- Trước mỗi request đối tác, facade kiểm tra session CRM qua endpoint nội bộ chỉ đọc `SFinanceLocalAccess/Index`; chỉ chấp nhận HTTP 204, timeout 10 giây. Chưa đăng nhập thì chuyển tới login CRM; endpoint này trả 404 khi truy cập qua cổng public local 5055.
- Gateway lắng nghe **loopback** `127.0.0.1:5055` và `127.0.0.1:5444`; IIS Express ở loopback 5056/5443. Phương án cô lập origin HTTPS `https://sfinance-gateway.localhost:5444/` vẫn có để kiểm tra riêng.
- Chế độ cùng origin cần cả `LocalFacadeEnabled=true`, `LocalSharedOriginApproved=true`, môi trường Development, Host localhost/port đúng và remote IP loopback. Gateway từ chối khởi động ở Production nếu có bật facade. Chỉ phần localhost HTTP được người dùng chấp nhận; TLS tới website đối tác vẫn được kiểm tra đầy đủ.
- Prefix được bỏ đúng một lần khi gửi upstream; Location và cookie Path được chuyển về `/sfinance`. Cookie/header CRM bị lọc trước khi gửi đối tác; cookie đối tác cũng bị lọc ở nhánh chuyển tới CRM. Origin/Referer được kiểm tra đúng local authority trước khi ánh xạ sang origin đối tác; không bỏ CSRF token/CSP.
- Tài nguyên, link, form và fetch có URL gốc `/...` với Referer dưới `/sfinance` nhận redirect 307 về prefix trước khi forwarding. 307 giữ method/body của POST. Request cùng đường dẫn từ trang CRM vẫn đi tới CRM. Không sửa HTML/JS hoặc gỡ CSP/SRI để ép tương thích.
- **Giới hạn:** JavaScript dùng `history.pushState` về root, request không có Referer, WebSocket ở root hoặc URL tuyệt đối tới domain đối tác có thể thoát prefix. Không thể khẳng định toàn bộ điều hướng/CSS/login đã hoạt động khi chưa kiểm thử phiên thật. Cùng origin cho phép JavaScript đối tác truy cập origin CRM; đây là ngoại lệ local người dùng đã chấp nhận, không phải bảo đảm cô lập tương đương hostname riêng.
- `AllowLocalCompatibilityTest=true` chỉ dùng cho Development, request loopback và hostname `.localhost`. Không đánh dấu `CompatibilityConfirmed`/`ProxyCompatibilityConfirmed` là đã đạt khi chưa kiểm thử website thật. Cơ chế local không bỏ qua TLS, network gate, Origin/Referer, cookie/header policy hoặc quyền truy cập đối tác.
- Đã tạo chứng thư local 30 ngày với SAN `localhost` và `sfinance-gateway.localhost`, private key không export; trust public certificate trong CurrentUser Root của tài khoản chạy thử. Thêm một hosts mapping và HTTP.sys SSL binding `127.0.0.1:5443`. Không thay site/binding/certificate Production.
- HTTPS CRM trả 200 ở trang login. Gateway trả nguyên trang lỗi SFinance/Cloudflare với HTTP 403; nội dung cho biết không tìm thấy trang yêu cầu. Chưa xác định được rule phía đối tác gây 403; không có bằng chứng login hoặc nghiệp vụ đã hoạt động.
- Mẫu đối chiếu gửi quản trị đối tác: GET login từ IP `115.79.5.244`, lúc `2026-12-01T00:44:51Z` (07:44:51 Việt Nam), HTTP 403, `CF-Ray: a62e36f70a480451-HKG`. Kiểm tra cả whitelist và các rule Cloudflare/WAF theo request ID; không suy đoán rằng whitelist chưa có hoặc tìm cách vượt rule.
- Cookie allowlist local chỉ gồm `__cf_bm` quan sát trên trang lỗi, đã kiểm tra Secure/HttpOnly/Domain. Cookie/token đăng nhập thật và API cần review tiếp khi có thể tải trang login; Authorization vẫn mặc định chặn.

Khởi động lại bản local (PowerShell chạy với quyền quản lý certificate/HTTP.sys):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\sfinance\Start-SFinanceLocal.ps1
```

Script dùng SDK .NET 10 portable đã chuẩn bị hoặc `dotnet` cài sẵn, cần build gateway Release và CRM trước. Các tiến trình chạy ẩn, manifest ở `.verification/sfinance-local/state.json`. Nếu local certificate hết hạn, dừng và gỡ setup local bằng lệnh cleanup trong mục rollback rồi tạo lại. Không dùng chứng thư local cho Production.

## 1. Kết luận kiến trúc và kế hoạch

Source hiện tại là **ASP.NET MVC 5.2.7 / .NET Framework 4.8 / System.Web**, không phải ASP.NET Core. Điều này thể hiện tại `VS_LOAN.Core.Web.csproj`, `packages.config`, `Global.asax.cs`, `Web.config` và các project phụ thuộc. Không thêm YARP trực tiếp vào ứng dụng này, không chuyển framework CRM chỉ để có chức năng truy cập đối tác.

Các lớp hiện có:

| Thành phần | Vai trò / ảnh hưởng tới thiết kế |
|---|---|
| `VS_LOAN.Core.Web` | MVC controller/view, Web API, route, bundle; chạy IIS/IIS Express; startup bằng `Global.asax` |
| `VS_LOAN.Core.Entity`, `VS_LOAN.Core.Utility` | Entity/model, quyền và tiện ích dùng chung |
| `VS_LOAN.Core.Business`, `VS_LOAN.Core.Repository`, `VS_LOAN.Core.Nhibernate` | Nghiệp vụ, SQL/stored procedure và truy cập dữ liệu; module SFinance mới không gọi các lớp này |
| Các project dịch vụ HTTP/F88/MCredit | Tích hợp nghiệp vụ hiện có; không tái sử dụng phiên/API của các dịch vụ này cho website SFinance |
| `App_Start/UnityMvcActivator.cs`, `UnityConfig.cs` | Unity MVC dependency resolver đang dùng; đăng ký hai interface của module tại đây |
| `Helpers/CheckPermission` và `GlobalData.User` | Quyền CRM dựa trên session hiện có; giữ nguyên filter và luồng đăng nhập hiện tại |
| `RouteConfig.cs` | Thêm route chính xác `sfinance` trước route mặc định; không thêm catch-all vào CRM |

`Web.config` có thiết lập Windows authentication nhưng ứng dụng còn có login/session và forms cookie riêng. Vì vậy không thay bằng một cấu hình ASP.NET Core authentication hoặc `[Authorize]` mới. Không thay global CORS, session, login, SQL schema hoặc luồng đẩy lead đang có. CRM không có `Program.cs`; `Program.cs` bàn giao thuộc **gateway độc lập**.

Kế hoạch đã áp dụng:

1. Xác minh framework, startup, DI, route và quyền trước khi sửa.
2. Kiểm tra egress/TLS bằng một GET không đăng nhập; không tìm cách vượt phản hồi 403.
3. Tạo module điểm vào `/sfinance` trong CRM, cấu hình JSON riêng và mặc định tắt.
4. Chuẩn bị gateway ASP.NET Core/YARP ở hostname riêng, có kiểm soát mạng và chặn khi thiếu điều kiện; không gắn vào pipeline CRM.
5. Build, kiểm thử bằng dữ liệu giả lập, bàn giao hướng dẫn HTTPS/IIS/kiểm thử/rollback. Chỉ quyết định phương án vận hành sau khi có sự cho phép và bằng chứng tương thích.

## 2. Lựa chọn VPN, YARP và IIS ARR

| Phương án | Ưu điểm | Điều kiện / giới hạn | Kết luận |
|---|---|---|---|
| VPN có tuyến và SNAT qua egress được whitelist | Browser dùng domain thật, giữ origin, TLS, cookie, URL, CSP/CORS/CSRF và các chức năng website | Đối tác cho phép; quản lý người dùng VPN, route cả các domain/API được phép, DNS, NAT và IP public cố định | Ưu tiên nếu mục tiêu quan trọng nhất là giao diện/chức năng nguyên bản |
| YARP chạy ứng dụng ASP.NET Core riêng | DI, streaming, kiểm soát header/cookie, bảo trì bằng C#; tách khỏi CRM 4.8 | Phải được phép reverse proxy; cần hostname HTTPS riêng, mạng riêng/IP allowlist và kiểm thử thực tế; không bảo đảm tương thích tuyệt đối | Phương án reverse proxy ưu tiên có điều kiện; source chuẩn bị trong `SFinance.Gateway` |
| IIS ARR + URL Rewrite | Có thể vận hành bằng IIS, không cần nhúng thư viện vào CRM | Vẫn gặp giới hạn origin, absolute URL, cookie, CSRF, CSP và cần sự cho phép; outbound rewrite HTML không sửa được mọi JS/fetch/WebSocket | Không triển khai song song ARR để thử ép website hoạt động; chỉ xem xét nếu tiêu chuẩn hạ tầng yêu cầu |

Một VPN chỉ cài trên server không tự đổi IP đầu ra của browser người dùng. Cần VPN client hoặc mạng nội bộ định tuyến browser tới đích qua gateway/NAT đã được phép. Link CRM lúc đó chỉ mở URL thật của SFinance.

Trên Production, không phục vụ HTML/JavaScript đối tác tại `crm.vietstargroup.vn/sfinance/*`: cùng origin cho phép JavaScript đối tác truy cập storage và gọi endpoint CRM bằng credential của browser. Lọc cookie ở server không loại bỏ quyền cùng origin đó. Ngoại lệ local hiện tại đã được người dùng chấp nhận riêng, không thay kết luận bảo mật Production. Các URL gốc `/login`, `/api`, `/assets` còn có thể rơi vào route CRM. Khác cổng trên cùng hostname không cô lập cookie.

Vì vậy yêu cầu `/sfinance` được đáp ứng dưới dạng **điểm vào có kiểm tra quyền**, sau đó redirect tới domain thật qua VPN hoặc tới root của hostname gateway riêng. Nếu bắt buộc thanh địa chỉ luôn giữ `/sfinance` và không chấp nhận đổi origin, chưa có giải pháp tổng quát đáp ứng đồng thời bảo mật và giữ nguyên toàn bộ website; cần trao đổi lại với đối tác.

```mermaid
flowchart LR
  B[Browser] -->|CRM login hiện có| C[CRM /sfinance]
  C -->|VPN: redirect HTTPS| P[Domain thật SFinance]
  C -->|YARP: redirect HTTPS| G[Hostname gateway riêng]
  B -->|Chỉ qua mạng được phép| G
  G -->|HTTPS; egress được whitelist| P
```

Không có SSO, đồng bộ tài khoản hay API nghiệp vụ trong module. Đăng nhập CRM không cấp quyền truy cập trực tiếp gateway: gateway có ranh giới mạng độc lập. Không chia sẻ cookie đăng nhập CRM để làm SSO.

## 3. Kết quả kiểm tra kết nối

Chạy `tools/sfinance/Test-SFinanceConnectivity.ps1` từ máy workspace, lúc `2026-11-30T23:17:21Z` (06:17 ngày 01/12/2026 giờ Việt Nam):

| Kiểm tra | Kết quả |
|---|---|
| IP public đầu ra quan sát được | `115.79.5.244` |
| DNS đối tác | `104.18.5.237`, `104.18.4.237` |
| GET login, không Cookie/Authorization, không theo redirect | HTTP **403** |
| Kiểm tra chứng thư TLS mặc định | Thành công |
| Header quan sát trên trang 403 | `X-Frame-Options: SAMEORIGIN`, HSTS `max-age=2592000; includeSubDomains`; tên cookie `__cf_bm` |

Báo cáo tại `.verification/sfinance-connectivity.json` không chứa giá trị cookie, password hay token. Script không đọc body, không lưu cookie jar. Kết quả **không chứng minh whitelist**, không kết luận được nguyên nhân 403 là IP/WAF/chính sách khác, không phản ánh được header của website sau đăng nhập. Không dùng iframe để xử lý trường hợp này.

IP trên chưa được xác minh là IP Production IIS. Sau khi được phép, chạy cùng script trên **đúng máy/IIS egress**, cùng tuyến DNS/NAT/proxy thực tế và đối chiếu với phía đối tác. Script dùng kết nối trực tiếp; nếu hạ tầng bắt buộc outbound proxy, kết quả phải được kiểm tra lại theo tuyến đó. Chưa kiểm tra egress IPv6 hoặc các API/CDN/domain phụ sau đăng nhập.

Đọc cấu hình IIS trên máy đang làm việc ghi nhận site `smbfinace` chỉ có binding `http *:80:`; không thấy binding HTTPS trong danh sách site này. Chưa đối chiếu DNS/load balancer để khẳng định đây là site đang phục vụ `crm.vietstargroup.vn`. Không sửa binding hoặc chứng thư. HTTPS Production vẫn là điều kiện chưa hoàn thành.

## 4. Phạm vi tương thích và giới hạn

| Hạng mục | Mã chuẩn bị / việc cần kiểm chứng |
|---|---|
| GET, HEAD, OPTIONS, POST, PUT, PATCH, DELETE | YARP giữ phương thức, query và body; test fake transport bao phủ các verb. CONNECT/TRACE bị chặn; đích không lấy từ URL người dùng |
| Query string và body | Không parse/serialize lại form/JSON/binary. Giữ encoding và query lặp; không ghi log; xác minh thêm với form multipart thực tế |
| Cookie/session | Không dùng CookieContainer; cookie do browser của từng người giữ. Chỉ chuyển tên cookie đã review; chặn tên CRM; cookie Domain được phép đổi thành host-only của gateway; giữ Path/Secure/HttpOnly/SameSite/Expires/MaxAge |
| JWT / Authorization | Mặc định từ chối Authorization. Chỉ cho Bearer của đối tác sau review bằng `ForwardPartnerBearerToken`; không chấp nhận Basic/NTLM/Negotiate/Digest. Không đủ cơ sở để bật cờ này hiện nay |
| Login/logout | Độc lập CRM. Gateway không có kho account/session; redirect upstream chính xác được đổi sang gateway; logout phải xóa đúng cookie/path và vô hiệu phiên tại đối tác |
| Redirect | Relative URL thông thường giữ nguyên; absolute/network-path URL chỉ đổi khi đúng upstream origin. Chặn redirect origin khác hoặc backslash mơ hồ; luồng đăng nhập đa domain cần đánh giá riêng |
| JS, CSS, ảnh, font, tài nguyên gốc | Root-relative hoạt động tại root hostname gateway; content trả về dạng stream. Không sửa nội dung HTML/JS hoặc inject script |
| Absolute URL | URL domain đối tác trong HTML/JS/CSS/service worker vẫn đi thẳng tới đối tác; có thể bị whitelist/CORS chặn. Đây là điều kiện loại phương án proxy nếu không thể xử lý bằng cấu hình được đối tác cho phép |
| AJAX/fetch/XHR/API | Đường dẫn cùng origin có thể đi qua gateway; domain API khác chưa được hỗ trợ. Không mở một proxy đích tùy ý để giải quyết |
| WebSocket/SignalR | YARP hỗ trợ nâng cấp kết nối; chuẩn bị header cần thiết. Phải bật IIS WebSocket Protocol, kiểm tra transport/fallback, Origin, idle timeout và từng Hub thực tế |
| Upload | Streaming, mặc định tối đa 50 MiB; IIS và app cùng giới hạn. Test request body binary chưa thay thế được upload multipart thật/AV/temp-file policy của IIS |
| Download | Streaming, không cache ứng dụng; giữ Content-Disposition, Range, Content-Range. Cần kiểm tra hash, resume, tên file Unicode, file lớn và ngắt kết nối |
| CORS | Không mở wildcard ở gateway, không sửa header để ép browser chấp nhận. CORS của CRM hiện có không được kế thừa sang site riêng |
| CSP/X-Frame-Options | Giữ header đối tác; không gỡ để nhúng iframe. CSP có origin tuyệt đối có thể chặn API/script ở origin gateway |
| CSRF / Origin / Referer | Gateway kiểm tra Origin/Referer cùng public origin khi có; không tin `Origin: null`, không sửa Origin/Referer thành đối tác để vượt CSRF. Đối tác có thể từ chối origin gateway, khi đó cần VPN hoặc hỗ trợ chính thức |
| HTTPS/TLS | Cả browser→CRM, browser→gateway và gateway→đối tác phải hợp lệ. Không callback bỏ kiểm tra certificate, không `curl -k`, không tắt TLS validation |
| Timeout/lỗi | Connect timeout 15 giây, activity timeout mặc định 120 giây (10–600); activity timeout là khoảng không hoạt động, không phải thời lượng tối đa toàn phiên. Lỗi trả chung 502/504; không retry POST tự động |
| Phiên nhiều người dùng | Không dùng cookie jar/session chung. Test fake hai browser khác cookie; phải kiểm tra thực tế bằng hai browser profile và hai account được phép |
| Credential CRM | Gateway hostname riêng, allowlist cookie/header, chặn các tên session/auth/remember-cookie CRM đã biết. Kiểm tra thêm cookie Domain và custom auth hiện có trước khi triển khai |

Cookie đối tác có cùng tên với cookie CRM, cookie không Secure, cookie Domain chưa duyệt hoặc luồng cross-domain có thể khiến gateway từ chối. Danh sách mặc định rỗng là chủ ý: không đoán tên cookie/token cần chuyển. Không sửa tên cookie vì JS đối tác có thể đọc chúng.

“Không lưu password/cookie/token tại CRM” ở đây là không lưu vào database, session, cache, file hay cookie jar dùng chung và không ghi log. Reverse proxy giải mã TLS nên **bắt buộc xử lý credential tạm thời trong bộ nhớ request**; browser vẫn cần giữ cookie/token của phiên SFinance. Nếu yêu cầu cấm cả xử lý tạm thời tại ứng dụng trung gian, chọn VPN tầng mạng; reverse proxy HTTPS không đáp ứng được.

Gateway cũng có thể gặp CAPTCHA/WAF, device fingerprint, WebAuthn, hardcode origin, signed callback URL hoặc service worker scope không tương thích. Không giả lập/bỏ các kiểm soát này. Chuyển sang VPN hoặc yêu cầu đối tác cung cấp phương thức truy cập được hỗ trợ.

## 5. Mã nguồn và NuGet

| File | Nội dung |
|---|---|
| `VS_LOAN.Core.Web/Modules/SFinance/SFinanceAccess.cs` | Options, interface/settings JSON, service quyết định và chặn theo điều kiện |
| `VS_LOAN.Core.Web/Controllers/SFinanceController.cs` | GET có `CheckPermission` hiện có, 503 khi tắt, no-store và redirect cấu hình cố định khi đủ điều kiện |
| `VS_LOAN.Core.Web/Views/SFinance/Index.cshtml` | Trang trạng thái bằng layout CRM |
| `VS_LOAN.Core.Web/App_Data/SFinance/appsettings*.json` | Base/Production tắt; Development bật local pilot; App_Data không phục vụ trực tiếp |
| `VS_LOAN.Core.Web/App_Start/UnityConfig.cs` | Đăng ký `ISFinanceSettings`, `ISFinanceAccessService` |
| `VS_LOAN.Core.Web/App_Start/RouteConfig.cs` | Route chính xác `/sfinance` và `/sfinance/login`; không catch-all tại MVC |
| `VS_LOAN.Core.Web/Controllers/SFinanceLocalAccessController.cs` | Session check read-only, chỉ Development/loopback, không đổi login CRM |
| `VS_LOAN.Core.Web/VS_LOAN.Core.Web.csproj` | Bao gồm source/view/config mới khi build/publish |
| `SFinance.Gateway/SFinance.Gateway.csproj`, `global.json` | Project ASP.NET Core `net10.0` độc lập, SDK ổn định .NET 10 |
| `SFinance.Gateway/Program.cs` | DI/IHttpForwarder, transport không lưu cookie, logging tối thiểu, middleware chặn rồi mới forwarding |
| `SFinance.Gateway/GatewayOptions.cs`, `GatewayPolicy.cs` | Feature flag, xác nhận, HTTPS/Host/CIDR/Origin/verb/body/auth policy |
| `SFinance.Gateway/SafePartnerTransformer.cs` | Lọc header/cookie, kiểm tra và đổi redirect/cookie Domain có giới hạn |
| `SFinance.Gateway/LocalCrmFacade.cs`, `LocalPrefixTransformer.cs` | Facade HTTP Development đã được người dùng chấp nhận; tách nhánh CRM/đối tác và giữ prefix |
| `SFinance.Gateway/appsettings*.json`, `web.config` | Môi trường riêng, IIS ANCM in-process, giới hạn upload, stdout log tắt |
| `tests/SFinanceAccessTests.cs`, `run-sfinance-access-tests.ps1` | Kiểm thử module CRM |
| `tests/SFinance.Gateway.Tests/` | Console test .NET 10, synthetic context và real YARP với fake HTTP transport; không gọi SFinance |
| `tests/ManagementRegressionTests.cs` | Thêm view SFinance vào kiểm tra Razor và compile view hiện có |
| `tools/sfinance/Test-SFinanceConnectivity.ps1` | Kiểm tra egress/DNS/TLS/status đã được mô tả |
| `tools/sfinance/Start-SFinanceLocal.ps1`, `Stop-SFinanceLocal.ps1` | Thiết lập/chạy HTTPS loopback và rollback riêng cho Development |
| `.gitignore`, tài liệu này | Bỏ qua build output và hướng dẫn vận hành |

NuGet mới: **`Yarp.ReverseProxy` 2.3.0** trong gateway. `Microsoft.AspNetCore.App` lấy từ shared framework .NET 10. CRM dùng Newtonsoft.Json và Unity đã có, không thêm package mới. Test console không thêm test framework NuGet. Không thêm YARP vào solution CRM cũ để tránh kéo framework mới vào build hiện tại.

.NET 10 LTS được chọn cho gateway; không dùng SDK .NET 11 RC đang có trên máy. `.NET 8` đã hết hỗ trợ ngày 10/11/2026. Kiểm tra và cập nhật bản vá .NET 10/Hosting Bundle trước khi vận hành; không dùng runtime preview.

## 6. Cấu hình CRM

Source đầy đủ đã nằm trong các file ở bảng trên. Nội dung base `VS_LOAN.Core.Web/App_Data/SFinance/appsettings.json`:

```json
{
  "SFinance": {
    "Enabled": false,
    "AccessMode": "Disabled",
    "PartnerApprovalConfirmed": false,
    "EgressWhitelistConfirmed": false,
    "ProxyCompatibilityConfirmed": false,
    "RequireHttps": true,
    "PartnerLoginUrl": "https://los-sale.sfinance.com.vn/login?returnUrl=%2Flist-all",
    "GatewayOrigin": ""
  }
}
```

Loader đọc base rồi merge `appsettings.Development.json` hoặc `appsettings.Production.json` theo biến **`SFINANCE_ENVIRONMENT`**; mặc định Production, giá trị khác bị chặn. Production đặt `Enabled=false`, `AccessMode=Disabled` và loader luôn vô hiệu local pilot trong Production. Development hiện bật ReverseProxy, ghi nhận hai xác nhận của người dùng, đặt `AllowLocalCompatibilityTest=true`, `LocalHttpsOrigin=https://localhost:5443/`, `GatewayOrigin=https://sfinance-gateway.localhost:5444/`. Cấu hình lỗi/thiếu hoặc đọc thất bại đều trả trạng thái không khả dụng. File chỉ chứa URL và policy, không có credential.

Trong tương lai: `AccessMode=Vpn` chỉ redirect tới login đối tác sau các cờ cho phép, whitelist và kiểm tra HTTPS. `AccessMode=ReverseProxy` còn cần `ProxyCompatibilityConfirmed=true` và `GatewayOrigin` là HTTPS root của hostname riêng, khác hostname CRM và đối tác. `RequireHttps=false` làm truy cập bị chặn, không trở thành cách bỏ HTTPS. Không thêm tham số `url`/`returnUrl` từ người dùng làm đích proxy.

## 7. Cấu hình gateway và Program.cs

`Program.cs` có DI cho `GatewayPolicy`, `IOptionsMonitor<GatewayOptions>`, `IHttpForwarder` và singleton `HttpMessageInvoker`. Handler dùng `UseCookies=false`, `AllowAutoRedirect=false`, `UseProxy=false`, không default credential và không sửa TLS. Mỗi request phải qua đủ cờ, HTTPS thật, Host chính xác, CIDR thực, Origin/Referer và policy auth trước khi gọi `SendAsync`.

Base `SFinance.Gateway/appsettings.json`:

```json
{
  "AllowedHosts": "localhost",
  "Urls": "http://127.0.0.1:5088",
  "SFinanceGateway": {
    "Enabled": false,
    "PartnerApprovalConfirmed": false,
    "EgressWhitelistConfirmed": false,
    "CompatibilityConfirmed": false,
    "NetworkBoundaryConfirmed": false,
    "CookiePolicyReviewed": false,
    "UpstreamOrigin": "https://los-sale.sfinance.com.vn/",
    "PublicOrigin": "",
    "CrmHosts": ["localhost", "crm.vietstargroup.vn"],
    "AllowedClientNetworks": [],
    "PartnerCookieNames": [],
    "PartnerCookieDomains": [],
    "AdditionalRequestHeaders": [],
    "ForwardPartnerBearerToken": false,
    "ActivityTimeoutSeconds": 120,
    "MaxRequestBodyBytes": 52428800
  }
}
```

Gateway dùng quy tắc cấu hình ASP.NET Core: base, `appsettings.{ASPNETCORE_ENVIRONMENT}.json`, biến môi trường/command line. Production tắt cả feature và `LocalFacadeEnabled`/`LocalSharedOriginApproved`. Development hiện dùng HTTPS loopback 5444 và HTTP loopback 5055, `AllowLocalCompatibilityTest=true`. Kestrel chọn chứng thư subject `sfinance-gateway.localhost` từ LocalMachine/My, `AllowInvalid=false`. Kiểm tra **cấu hình hiệu lực**, bao gồm biến `SFinanceGateway__Enabled`, khi rollback; không chỉ nhìn base JSON. Khi publish Production phải đặt rõ `ASPNETCORE_ENVIRONMENT=Production`.

Các key chỉ dành cho bản thử được người dùng chấp nhận:

```json
{
  "LocalFacadeEnabled": true,
  "LocalSharedOriginApproved": true,
  "LocalFacadeOrigin": "http://localhost:5055/",
  "LocalCrmBackendOrigin": "http://localhost:5056/",
  "PartnerLoginPathAndQuery": "/login?returnUrl=%2Flist-all"
}
```

Chúng nằm dưới `SFinanceGateway` trong Development JSON; `AllowedHosts` có `localhost` và hostname gateway, `Urls` chỉ bind 127.0.0.1. Không trỏ backend về cùng cổng facade để tránh vòng lặp. Facade không cache kết quả auth, không theo redirect của session check, không chuyển Cookie/Token đối tác sang session CRM.

`AllowedHosts` phải là hostname gateway thực tế đã được chọn; không dùng `*`. `PublicOrigin` và `UpstreamOrigin` chỉ nhận HTTPS root, không userinfo/query/fragment. `AllowedClientNetworks` cần các CIDR của VPN/mạng được phép, không `0.0.0.0/0` hoặc `::/0`; mặc định rỗng chặn toàn bộ. Không lấy IP client từ `X-Forwarded-For` do browser gửi.

Cookie/header allowlist phải xuất phát từ phiên kiểm thử được phép và review của đối tác. Không chép tất cả header/cookie CRM sang allowlist. Không thêm `Authorization`, `Proxy-Authorization`, `Forwarded`, `X-Forwarded-*` hoặc `X-Crm-*` để lách policy. Bearer là một lựa chọn riêng và chỉ có ý nghĩa sau khi xác định token thuộc SFinance.

Không có endpoint công khai để đổi destination. Tên các cờ là ghi nhận cấu hình của quản trị viên, **không phải bằng chứng pháp lý/kỹ thuật rằng đã được cấp quyền**.

## 8. Chạy thử tại localhost:5055

### CRM hiện có

Từ thư mục repo, build bằng MSBuild hiện đại có .NET Framework 4.8 targeting pack và WebApplication targets. Lệnh đã dùng trên máy này:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' 'C:\Program Files\dotnet\sdk\7.0.410\MSBuild.dll' '.\VS_LOAN.Core.Web\VS_LOAN.Core.Web.csproj' /t:Build /p:Configuration=Debug /nologo /verbosity:minimal
powershell -NoProfile -ExecutionPolicy Bypass -File .\run-project.ps1
```

Nếu IIS Express đã chạy cổng 5055, dùng tiến trình đó; không khởi động trùng. Trên máy khác dùng MSBuild/Visual Studio phù hợp thay đường dẫn công cụ, không dùng `dotnet run` với MVC 5. SDK 7 chỉ là công cụ build cũ sẵn có của workspace, không phải runtime gateway khuyến nghị.

Với lệnh chạy CRM thông thường và môi trường mặc định Production, `http://localhost:5055/sfinance` vẫn bị tắt. Để dùng bản local đã bật, chạy `tools/sfinance/Start-SFinanceLocal.ps1` như mục đầu. Đăng nhập CRM tại cổng 5055 rồi mở `/sfinance/login?returnUrl=%2Flist-all`. Nhánh này giữ prefix trên cùng origin theo xác nhận riêng của người dùng; tuyệt đối không mang cấu hình HTTP/cùng origin này ra Production.

Chạy các kiểm thử không dùng database:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-sfinance-access-tests.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-management-tests.ps1
```

### Build/test gateway và chạy local

Cài SDK .NET 10 ổn định trên máy phát triển. Tại thư mục gateway để áp dụng `global.json`:

```powershell
Set-Location .\SFinance.Gateway
dotnet restore
dotnet build -c Release
dotnet run --project ..\tests\SFinance.Gateway.Tests\SFinance.Gateway.Tests.csproj -c Release
```

Để chạy, quay về repo và dùng `tools/sfinance/Start-SFinanceLocal.ps1`; script chuyển IIS Express về 5056 trước khi gateway nhận 5055. Không chạy `dotnet run` đồng thời với các tiến trình do script đã khởi động vì sẽ trùng cổng. Khi sửa DLL gateway cần dừng đúng gateway local trước build trên Windows để tránh file đang được sử dụng, sau đó khởi động lại script.

Development hiện cần chứng thư do script local tạo và bind HTTPS 5444/HTTP 5055. Nếu chỉ kiểm tra trạng thái tắt, đặt `ASPNETCORE_ENVIRONMENT=Production` rồi chạy; base bind loopback HTTP 5088 và trả 503. Không dùng IP public của máy để thử. Fake transport trong tests không kết nối đối tác. Khác port `localhost` không đáp ứng cô lập cookie.

## 9. HTTPS và publish IIS Production

**CRM đã được triển khai; gateway đã có site riêng nhưng chỉ phục vụ trang chờ 503.** Host được chọn là `sfinance.smartbank.com.vn`, CIDR cấu hình là `115.79.5.244/32`. Chưa có HTTPS, Hosting Bundle .NET 10 và kiểm thử tương thích thực tế. Các cờ chuyển tiếp vẫn tắt dù quyền truy cập trung gian/whitelist đã được người dùng xác nhận.

### Điều kiện trước khi bật

1. Đối tác xác nhận bằng văn bản phạm vi người dùng, reverse proxy/VPN, các hostname/API/CDN, IP egress và chính sách phiên/thiết bị.
2. Xác minh IP public trên server thật, NAT cố định và whitelist từ phía đối tác; HTTP 200 đơn lẻ không thay thế xác nhận quyền.
3. Cấp chứng thư hợp lệ cho CRM, tạo binding HTTPS 443/SNI đúng hostname, kiểm tra chain/hạn dùng và kết nối HTTPS tới backend đối tác. Sau khi xác minh, cấu hình HTTP→HTTPS redirect cho CRM. Chỉ bật HSTS sau khi xác nhận các hostname bị ảnh hưởng; không bật `includeSubDomains` một cách suy đoán.
4. Chọn hostname HTTPS gateway riêng. Ưu tiên domain đăng ký riêng để tránh cookie Domain CRM; nếu cùng domain cha, phải kiểm tra host-only/Domain của mọi cookie, cookie tossing và phạm vi same-site. Khác hostname đơn thuần chưa chứng minh không nhận cookie CRM.
5. Gateway site/app pool riêng; bật yêu cầu VPN/IP restriction độc lập với CRM. Không mở cổng Kestrel ra Internet; không có binding công khai cho phép bỏ qua network gate. Mọi người trong mạng được phép truy cập URL gateway trực tiếp vẫn phải thuộc phạm vi được đối tác chấp thuận.
6. Với ANCM in-process, kiểm tra scheme và RemoteIpAddress thực tế do IIS cung cấp. Nếu thêm load balancer/reverse proxy phía trước, thiết kế trusted-proxy cụ thể trước khi dùng; không tin mọi `X-Forwarded-*`, không đưa loopback vào allowlist chỉ để vượt lỗi.
7. Kiểm thử cookie/header/auth/Origin/redirect và danh mục SF01–SF15 bên dưới; nếu phải bỏ CSP/CSRF/TLS mới chạy được thì không bật.

### Đóng gói CRM

Dùng quy trình publish MVC 5 hiện có; ví dụ chỉ tạo artifact trong workspace, không chép thẳng lên live:

```powershell
& 'C:\Program Files\dotnet\dotnet.exe' 'C:\Program Files\dotnet\sdk\7.0.410\MSBuild.dll' '.\VS_LOAN.Core.Web\VS_LOAN.Core.Web.csproj' /t:Build /p:Configuration=Release /p:DeployOnBuild=true /p:WebPublishMethod=FileSystem /p:PublishProfile=LOAN /p:publishUrl=C:\vietbank\vs_loan_hung\artifacts\publish\crm /p:DeleteExistingFiles=false /p:ExcludeApp_Data=false /nologo
```

Lệnh trên là ví dụ khi máy có đầy đủ Web Publishing targets. Máy hiện tại dùng target shim nên đợt triển khai đã build Release bằng MSBuild và đóng gói Content/DLL bằng script riêng, giữ cấu hình vận hành từ bản đang deploy. Gói có view và JSON base/Production dưới `App_Data/SFinance`, loại JSON Development. Đã backup, dùng `app_offline.htm`, dừng đúng pool khi copy, kiểm tra SHA256 rồi mở lại site. Không sao chép credential Development đè Production. CRM vẫn dùng app pool .NET CLR v4.0; SFinance giữ tắt.

### Đóng gói gateway riêng

```powershell
Set-Location .\SFinance.Gateway
dotnet publish .\SFinance.Gateway.csproj -c Release --no-self-contained -o ..\artifacts\publish\sfinance-gateway
```

Cài **ASP.NET Core Hosting Bundle .NET 10 bản vá được hỗ trợ** trên Windows Server tương thích, lập lịch restart IIS nếu installer yêu cầu. App pool gateway: No Managed Code, identity riêng, quyền read/execute artifact, không cấp ghi thư mục ứng dụng nếu không cần. Tạo IIS website root riêng, HTTPS certificate/binding đã kiểm tra, không tạo child application `/sfinance` dưới site CRM.

`SFinance.Gateway/web.config` đã chuẩn bị handler `AspNetCoreModuleV2`, `hostingModel=inprocess`, `stdoutLogEnabled=false`, `maxAllowedContentLength=52428800`. Không cần ARR cho mô hình ANCM in-process này. Bật Windows feature IIS WebSocket Protocol nếu ca sử dụng cần. IIS request filtering có thể chặn verb/encoded path trước app: chỉ điều chỉnh theo request hợp lệ được kiểm thử, không tắt toàn bộ filtering.

Không thêm rule rewrite proxy vào `Web.config` CRM. App_Data/settings và mặc định appsettings của gateway không chứa secret. Không kế thừa wildcard CORS hoặc các rule của CRM cho site gateway.

Script chuẩn bị đã dùng: `tools/sfinance/Initialize-SFinanceProduction.ps1 -PublishedDirectory <gói-publish-trong-workspace>`. Script chỉ chấp nhận gói Production tắt forwarding, tạo backup IIS/JSON CRM, xác minh SHA256, tạo site/pool riêng với logging tắt và giữ `app_offline.htm`. Script từ chối ghi đè site/pool đã tồn tại. Không chạy script này để bật proxy; các điều kiện HTTPS, mạng và cookie cần được hoàn thành riêng.

Nếu cần rollback lần tách hostname: dừng và gỡ **đúng** site/pool `sfinance-gateway` sau khi đối chiếu root/binding với manifest; giữ nguyên `smbfinace`. Khôi phục duy nhất JSON Production CRM từ đường dẫn backup trong manifest nếu chưa có chỉnh sửa mới hơn. Giữ lại thư mục artifact để đối chiếu. Backup IIS toàn bộ là phương án dự phòng, cần tránh ghi đè những cấu hình IIS khác đã đổi sau thời điểm backup.

Tắt IIS access logging/FREB/body capture trên **site gateway**, hoặc thiết kế log đã loại query/path nhạy cảm trước khi bật. Tắt/loại trừ HTTP logging, APM dependency URL capture, ARR trace, stdout, packet capture có credential. Không thu HAR thật có cookie/token để đính kèm ticket. Ứng dụng chỉ xuất mã sự kiện lỗi cố định, không exception detail, URL, body, account, Cookie hoặc Authorization. Kiểm tra cả log hạ tầng/WAF được quản lý theo cùng yêu cầu không lưu credential.

50 MiB là giới hạn chuẩn bị, chưa phải kích thước được đối tác hỗ trợ. Khi cần đổi phải đối chiếu IIS request limit, application limit, timeout, khả năng mạng và chính sách upload; không đặt unlimited. Không cache response credential và không bật shared output cache cho gateway.

## 10. Kiểm thử và bằng chứng

Kết quả hiện tại:

- CRM build Debug thành công: **0 lỗi, 17 warning** của source/reference hiện có; log `.verification/sfinance-crm-build.log`. Không xác nhận đã xử lý các warning ngoài phạm vi.
- **36 kiểm thử SFinance access đạt**; **59 kiểm thử management/Razor không database đạt** sau thay đổi prefix local, bao gồm parse/compile view mới, route login và từ chối returnUrl ngoài origin.
- Gateway và project test build Release bằng SDK **10.0.404**: **0 lỗi, 0 warning**. SDK được tải cục bộ trong `.verification/dotnet10`, đối chiếu SHA512 từ release metadata chính thức; không thay SDK toàn hệ thống hay cài Hosting Bundle trên IIS.
- **82 kiểm thử gateway đạt**, dùng context giả lập và `IHttpForwarder` thật với fake transport; không gửi request tới đối tác. Bao gồm local facade bị chặn trong Production/từ client không loopback, session check phải đúng 204, redirect/cookie prefix, giữ query/body, lọc cookie hai chiều và kiểm tra Origin.
- Smoke localhost: `/sfinance` khi chưa đăng nhập trả **302** về route login hiện có (`/`); `/sfinance/api/probe` trả **404**; `/Employee/Login` trả **200**.
- Đợt chuẩn bị đã kiểm tra gateway tắt trả 503. Hiện CRM local đã restart với binding 5055/5443 trên loopback; gateway HTTPS 5444 đang chạy. GET trang login CRM HTTP/HTTPS trả 200; GET login SFinance qua gateway trả nguyên HTTP 403 của đối tác; chứng thư được kiểm tra bình thường, không callback bỏ SSL.
- Đã chạy stop/start local thành công, phục hồi và bật lại hai tiến trình; gateway live từ chối Origin ngoài trước khi forwarding. Chưa chạy cleanup xóa certificate/hosts vì bản local đang được giữ hoạt động.
- Sau khi bật facade, smoke thật: login CRM cổng 5055 trả 200; URL SFinance yêu cầu login CRM (302); endpoint session nội bộ bị ẩn (404 ở 5055, 401 khi chưa có session ở 5056); returnUrl tuyệt đối bị chặn 400. Chrome test bằng cookie giả xác nhận vẫn giữ được Secure cookie trên HTTP localhost; không bỏ thuộc tính Secure.
- Rollback bản facade đã chạy thử: dừng gateway/IIS Express local, khôi phục CRM HTTP 5055 trả 200, rồi khởi động lại bản prefix thành công. Các listener đang giữ là 5055/5056/5443/5444 trên 127.0.0.1.

Không có migration database cho chức năng SFinance này. Chưa test redirect bằng phiên CRM đã đăng nhập thực tế sau restart; đã kiểm tra controller/filter/service và compile Razor. CRM đã publish/deploy; gateway Production hiện có site riêng chỉ phục vụ trang chờ như mục trạng thái đầu tài liệu. Chưa cấu hình HTTPS hoặc thay firewall, chưa đăng nhập SFinance hay kiểm thử nghiệp vụ đối tác. Báo cáo kết nối mới nhất `.verification/sfinance-smartbank-connectivity.json` ghi nhận các xác nhận của người dùng và kết quả 403 thực tế ngày 02/12/2026.

| Mã | Ca kiểm thử / tiêu chí đạt | Trạng thái |
|---|---|---|
| SF01 | Flag tắt, thiếu approval/whitelist/network/cookie review: không có upstream traffic; Production thiếu compatibility phải chặn | Unit gate; GET login thật qua local pilot nhận 403 |
| SF02 | `/sfinance` yêu cầu login CRM; route CRM cũ và API không bị gateway bắt | Unit route/filter; smoke 302 entry / 404 subpath / 200 login đạt |
| SF03 | HTTP, sai Host, giả XFF/Origin/Referer, CIDR rỗng/toàn Internet, CONNECT bị chặn; không open proxy | Gateway fake-context test |
| SF04 | Login SFinance bằng account thử được cấp; không tự đăng nhập từ CRM; MFA/CAPTCHA hoạt động | Chưa được phép kiểm thử |
| SF05 | Hai browser profile/hai account; phiên/cookie/token không lẫn; CRM logout độc lập SFinance | Synthetic cookie test; thực tế chưa kiểm thử |
| SF06 | Logout SFinance, refresh/back, login account khác; cookie bị xóa đúng và phiên server kết thúc | Chưa kiểm thử |
| SF07 | GET/POST/PUT/PATCH/DELETE, JSON/form, tiếng Việt, query lặp/encoded giữ nguyên; CSRF thiếu/sai bị từ chối | YARP fake transport; đối tác chưa kiểm thử |
| SF08 | Chuyển trang, absolute/relative/network-path redirect, returnUrl, refresh deep link; không lạc sang CRM | Transformer test; thực tế chưa kiểm thử |
| SF09 | JS/CSS/image/font, AJAX/fetch/XHR và API domain phụ tải đủ; không CSP/CORS lỗi | Chưa kiểm thử |
| SF10 | Upload multipart đúng giới hạn, sát giới hạn, quá giới hạn, hủy upload; kết quả ở đối tác đúng | Binary/gate test; upload thật chưa kiểm thử |
| SF11 | Download file lớn, tên Unicode, Content-Disposition, Range/resume, hash đúng, hủy tải | Chưa kiểm thử thực tế |
| SF12 | WebSocket/SignalR connect/reconnect/fallback, idle timeout, hai người dùng và client rời mạng | Chưa kiểm thử |
| SF13 | TLS hợp lệ; cert sai/hết hạn phải lỗi; upstream chậm/mất mạng trả 502/504 không retry thao tác tạo dữ liệu | TLS GET đã kiểm tra; fault/TLS-negative chưa kiểm thử |
| SF14 | Không rò CRM cookie/header; multi Set-Cookie/Expires/Secure/HttpOnly/SameSite giữ đúng; log không có credential | Transformer tests; IIS/log/browser audit chưa làm |
| SF15 | Tắt cả entry/gateway, URL bookmark không dùng được; khôi phục artifact; CRM login/lead/employee vẫn chạy | Flag tests; diễn tập Production chưa làm |

Không đánh dấu các chức năng website đối tác là “đạt” từ unit test hoặc trang 403. Trước khi nghiệm thu cần tài khoản test do đối tác cấp, dữ liệu được phép và kiểm tra trên đúng cấu hình IIS/HTTPS/network Production-like. Các tác vụ làm thay đổi dữ liệu thật cần phạm vi thử riêng được thống nhất.

## 11. Rollback

Rollback bản local đang chạy, giữ sẵn chứng thư/hosts để có thể bật lại:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\sfinance\Stop-SFinanceLocal.ps1
```

Gỡ thêm đúng SSL binding, certificate/trust và dòng hosts do công cụ tạo (không đụng certificate/site khác):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\sfinance\Stop-SFinanceLocal.ps1 -RemoveLocalHttpsSetup
```

Hai lệnh khôi phục CRM HTTP 5055 với cấu hình Production/tắt SFinance. Với môi trường triển khai thật:

1. Đặt `SFinance.Enabled=false`, `AccessMode=Disabled` ở cấu hình môi trường CRM hiệu lực. Với gateway, đặt `SFinanceGateway.Enabled=false`; xóa/sửa biến môi trường hay command-line override đang bật. Recycle app pool cần thiết để đảm bảo cấu hình đã áp dụng.
2. Dừng site gateway hoặc khóa binding/firewall/network route. Chỉ tắt link CRM không chặn được người dùng giữ bookmark gateway hoặc WebSocket còn mở; cần đóng kết nối/stop gateway khi thu hồi quyền.
3. Nếu cần rollback source, khôi phục artifact/config đã backup và recycle đúng pool; chỉ thay các file của module. Không rollback dữ liệu lead/employee hay SQL vì module không có migration.
4. Kiểm tra CRM login, danh sách nhân viên, tạo/xem lead và API cũ; xác nhận `/sfinance` bị chặn và gateway không phát request upstream. Không hạ HTTPS về HTTP khi rollback.
5. Phiên/cookie đã ở browser không được CRM lưu; đăng xuất/thu hồi phiên tại SFinance theo quy trình đối tác nếu cần. Không tạo một kho token tại CRM chỉ để rollback.

## 12. Tài liệu chính thức đã đối chiếu

- [YARP direct forwarding](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/direct-forwarding?view=aspnetcore-10.0): DI, transport, streaming và giới hạn của `IHttpForwarder`.
- [YARP HTTP client configuration](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/http-client-config?view=aspnetcore-10.0): timeout và TLS.
- [YARP WebSockets](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/websockets?view=aspnetcore-10.0): upgrade và điều kiện hosting.
- [YARP authentication/authorization](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/authn-authz?view=aspnetcore-10.0): cần thiết kế quyền riêng cho proxy.
- [YARP header guidelines](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/yarp/header-guidelines): ảnh hưởng của origin và header.
- [IIS ARR + URL Rewrite](https://learn.microsoft.com/en-us/iis/extensions/url-rewrite-module/reverse-proxy-with-url-rewrite-v2-and-application-request-routing): khả năng và outbound rewrite.
- [NuGet Yarp.ReverseProxy 2.3.0](https://www.nuget.org/packages/Yarp.ReverseProxy/2.3.0).
- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core): chọn runtime ổn định còn hỗ trợ.
- [Set-Cookie](https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Set-Cookie): domain/path/prefix và cookie security.


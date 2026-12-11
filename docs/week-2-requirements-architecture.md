# Tuần 2 — Phân tích yêu cầu và kiến trúc

## 1. Mục tiêu hệ thống

Hệ thống cho phép tạo một chiến dịch với nhiều người nhận, xếp từng lượt gửi vào RabbitMQ và xử lý nền bằng Notification Worker. Campaign API lưu trạng thái trong SQLite để người dùng tra cứu tiến độ và yêu cầu thử lại các lượt đã thất bại.

Phạm vi hiện tại là bản mô phỏng phục vụ học tập. Worker chưa gửi email/SMS thật: địa chỉ bắt đầu bằng `fail@` được đánh dấu thất bại, các địa chỉ còn lại được đánh dấu thành công.

## 2. Yêu cầu chức năng

| Mã | Yêu cầu | Hiện thực |
|---|---|---|
| FR-01 | Tạo chiến dịch với tên, tiêu đề, nội dung và ít nhất một người nhận | `POST /campaigns`; kiểm tra các trường bắt buộc và danh sách không rỗng |
| FR-02 | Lưu chiến dịch và từng lượt gửi, ban đầu ở trạng thái chờ | SQLite qua EF Core; `Campaign` có nhiều `Delivery` |
| FR-03 | Đưa công việc gửi ra khỏi luồng HTTP để xử lý bất đồng bộ | API publish `SendNotificationJob` vào queue `notification.jobs` |
| FR-04 | Cập nhật kết quả từng lượt gửi | Worker gọi callback nội bộ; trạng thái được ghi là `Sent` hoặc `Failed` |
| FR-05 | Tra cứu chiến dịch và từng lượt gửi | `GET /campaigns`, `GET /campaigns/{id}`, `GET /campaigns/{id}/deliveries` |
| FR-06 | Yêu cầu xử lý lại các lượt thất bại | `POST /campaigns/{id}/retry-failed` đặt lại trạng thái và publish job mới |
| FR-07 | Khởi chạy các thành phần phụ thuộc trong môi trường demo | Docker Compose chạy API, Worker và RabbitMQ; SQLite/RabbitMQ dùng named volume |

## 3. Yêu cầu phi chức năng và giới hạn

- **Tách biệt xử lý:** API tiếp nhận yêu cầu nhanh, Worker xử lý queue độc lập.
- **Lưu trạng thái:** SQLite lưu chiến dịch và delivery; queue RabbitMQ được khai báo durable và message được đánh dấu persistent.
- **Khả năng khôi phục:** RabbitMQ có health check trong Compose. Worker dùng manual acknowledgement; lỗi xử lý sẽ nack và requeue.
- **Giới hạn độ tin cậy:** Chưa có transactional outbox, idempotency key hay trạng thái `Queued/Processing`. Gọi `/start` nhiều lần trước khi callback cập nhật trạng thái có thể publish trùng delivery.
- **Giới hạn retry:** Worker requeue lỗi không giới hạn và chưa có backoff/dead-letter queue. Thử lại delivery thất bại do mô phỏng hiện được kích hoạt thủ công qua API.
- **Bảo mật:** API/callback hiện chưa có xác thực. Mật khẩu RabbitMQ trong cấu hình Compose là thông tin demo; không dùng nguyên trạng cho môi trường thật.
- **Hiệu năng/quy mô:** SQLite và cấu hình một Worker phù hợp demo; chưa có phân trang, giới hạn kích thước chiến dịch hoặc đo tải.

## 4. Sơ đồ thành phần

```mermaid
flowchart LR
    U[Người dùng / Client] -->|HTTP| API[Campaign API<br/>ASP.NET Core Minimal API]
    API -->|EF Core| DB[(SQLite<br/>Campaigns + Deliveries)]
    API -->|Publish persistent job| Q[(RabbitMQ<br/>notification.jobs)]
    Q -->|Manual-ack consumer| W[Notification Worker<br/>.NET BackgroundService]
    W -->|POST kết quả| API
    subgraph Docker Compose
        API
        DB
        Q
        W
    end
```

## 5. Luồng nghiệp vụ

### Tạo và gửi chiến dịch

1. Client gọi `POST /campaigns` với thông tin chiến dịch và danh sách người nhận.
2. API tạo `Campaign` và một `Delivery` trạng thái `Pending` cho mỗi người nhận, rồi lưu vào SQLite.
3. Client gọi `POST /campaigns/{id}/start`.
4. API tạo một `SendNotificationJob` cho mỗi delivery đang `Pending` và publish vào RabbitMQ.
5. Worker nhận job, mô phỏng gửi, rồi gọi callback `/internal/deliveries/{id}/result`.
6. API ghi trạng thái `Sent` hoặc `Failed`; sau khi callback thành công, Worker ack message.
7. Client truy vấn `GET /campaigns/{id}` hoặc `/deliveries` để xem kết quả.

### Thử lại lượt thất bại

1. Client gọi `POST /campaigns/{id}/retry-failed`.
2. API chuyển các delivery `Failed` về `Pending`, xóa thông tin lỗi và publish job mới.
3. Worker xử lý lại và callback kết quả như luồng gửi ban đầu.

## 6. Mô hình dữ liệu

- **Campaign:** `Id`, `Name`, `Subject`, `Message`, `CreatedAtUtc`.
- **Delivery:** `Id`, `CampaignId`, `Recipient`, `Status`, `Error`, `CreatedAtUtc`.
- **DeliveryStatus:** `Pending`, `Sent`, `Failed`.
- Quan hệ một-nhiều từ Campaign đến Delivery; xóa chiến dịch sẽ cascade xóa các delivery liên quan.
- **SendNotificationJob:** contract dùng trong queue, chứa ID delivery/chiến dịch, người nhận, tiêu đề và nội dung.

## 7. API và thành phần nội bộ

| Method | Route | Mô tả |
|---|---|---|
| `POST` | `/campaigns` | Tạo campaign và delivery |
| `GET` | `/campaigns` | Liệt kê campaign |
| `GET` | `/campaigns/{id}` | Chi tiết và số lượng pending/sent/failed |
| `GET` | `/campaigns/{id}/deliveries` | Danh sách delivery |
| `POST` | `/campaigns/{id}/start` | Publish các delivery pending |
| `POST` | `/campaigns/{id}/retry-failed` | Đặt lại và publish các delivery failed |
| `POST` | `/internal/deliveries/{id}/result` | Callback kết quả từ Worker; hiện chưa có authentication |

## 8. Thành phần triển khai

- **Campaign API:** ASP.NET Core Minimal API, EF Core SQLite, RabbitMQ.Client.
- **Notification Worker:** .NET Worker Service, RabbitMQ consumer và HTTP callback tới API.
- **Notification Contracts:** message contract dùng chung giữa API và Worker.
- **RabbitMQ:** broker và management UI; Compose ánh xạ cổng `5672` và `15672`.
- **Docker Compose:** API tại `http://localhost:5297`; dữ liệu SQLite và RabbitMQ lưu trên named volume.

## 9. Hướng phát triển tiếp theo

Ưu tiên bổ sung kiểm thử tự động; tránh publish trùng bằng trạng thái xử lý/idempotency; thêm outbox để đồng bộ lưu DB và publish; giới hạn retry với backoff/dead-letter queue; bảo vệ callback; sau đó tích hợp một nhà cung cấp email thật.

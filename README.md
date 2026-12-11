# Hệ thống gửi thông báo hàng loạt

Ứng dụng mẫu tạo chiến dịch thông báo, đưa từng lượt gửi vào RabbitMQ và xử lý bất đồng bộ bằng Worker. Hiện Worker mô phỏng kết quả gửi để phục vụ trình diễn; chưa kết nối nhà cung cấp email/SMS thật.

## Kiến trúc

```mermaid
flowchart LR
    Client[Client / PowerShell] -->|REST API| API[Campaign API]
    API --> DB[(SQLite)]
    API -->|SendNotificationJob| MQ[(RabbitMQ)]
    MQ --> Worker[Notification Worker]
    Worker -->|DeliveryResult| API
```

Xem [phân tích yêu cầu và kiến trúc Tuần 2](docs/week-2-requirements-architecture.md) để biết luồng xử lý, API, dữ liệu và các giới hạn hiện tại.

## Chạy bằng Docker Compose

Cần cài Docker Desktop và bật Docker Engine. Từ thư mục chứa `docker-compose.yml`, chạy:

```powershell
docker compose up --build -d
docker compose ps
```

Campaign API lắng nghe tại `http://localhost:5297`. RabbitMQ Management có tại `http://localhost:15672` với tài khoản demo `notification_app` / `dev_only_change_me`.

Tắt các dịch vụ:

```powershell
docker compose down
```

## API chính

| Method | Đường dẫn | Mục đích |
|---|---|---|
| `POST` | `/campaigns` | Tạo chiến dịch và danh sách lượt gửi |
| `GET` | `/campaigns` | Liệt kê chiến dịch |
| `GET` | `/campaigns/{id}` | Xem trạng thái tổng hợp |
| `GET` | `/campaigns/{id}/deliveries` | Xem từng lượt gửi |
| `POST` | `/campaigns/{id}/start` | Đưa lượt đang chờ vào RabbitMQ |
| `POST` | `/campaigns/{id}/retry-failed` | Đưa các lượt thất bại vào hàng đợi lại |

Ví dụ tạo chiến dịch trong PowerShell:

```powershell
$body = '{"name":"Demo","subject":"Thông báo","message":"Xin chào","recipients":["an@example.com","binh@example.com"]}'
$campaign = Invoke-RestMethod -Uri 'http://localhost:5297/campaigns' -Method Post -ContentType 'application/json' -Body $body
$campaign
```

Worker hiện giả lập thất bại với địa chỉ bắt đầu bằng `fail@`; các địa chỉ khác được đánh dấu gửi thành công để kiểm tra luồng.

## Cấu trúc mã nguồn

- `src/Campaign.Api`: REST API, SQLite/EF Core và publisher RabbitMQ.
- `src/Notification.Worker`: consumer xử lý thông báo và gọi callback cập nhật kết quả.
- `src/Notification.Contracts`: message contract dùng chung.
- `docker-compose.yml`: cấu hình API, Worker, RabbitMQ và volume dữ liệu.

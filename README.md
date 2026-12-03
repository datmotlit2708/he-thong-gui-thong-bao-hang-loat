\# Hệ thống gửi thông báo hàng loạt



Hệ thống tạo chiến dịch, đưa từng lượt gửi vào RabbitMQ và xử lý chúng bất đồng bộ bằng Worker.



\## Kiến trúc



```text

Client → Campaign API → SQLite

&#x20;                   └→ RabbitMQ → Notification Worker → Campaign API


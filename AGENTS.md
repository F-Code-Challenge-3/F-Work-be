# Luật cho AI viết code trong F-Work-be

Đọc [ARCHITECTURE.md](ARCHITECTURE.md) trước khi viết code. Hai luật dưới đây AI đã từng làm sai:

1. **Không viết SQL, kể cả trong test.** Không dùng `FromSql`, `SqlQuery`, `ExecuteSql`, `NpgsqlCommand`. Viết bằng LINQ. Khóa dòng, hàng đợi, sửa nhiều dòng đều có cách viết ở mục 4 của `ARCHITECTURE.md`.
2. **`Request.cs` và `Response.cs` là hai file riêng trong mỗi module của `FWork.Service`.** Không gộp vào một file như `Contracts.cs`. Không khai báo DTO, interface hay validator trong `Service.cs`.

Trước khi báo xong việc, chạy hai lệnh này. Cả hai phải không in ra dòng nào:

```bash
git grep --untracked -nE "FromSql|SqlQuery|ExecuteSql|NpgsqlCommand|CommandText" -- "*.cs"
git grep --untracked -nE "(class|record) \w*(Request|Response|Dto)\b" -- "FWork.Service/*.cs" ":(exclude)*/Request.cs" ":(exclude)*/Response.cs"
```

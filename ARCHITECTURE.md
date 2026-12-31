# Kiến trúc Backend F-Work

Tài liệu bàn giao cho người làm BE. Cấu trúc theo `pegaxus-be`, bỏ những phần F-Work chưa cần. Đây là **thiết kế dự kiến**, code được viết dần theo từng issue.

Luật nghiệp vụ nằm trong repo `F-Work-document`: `business/business-rules.md`, `business/state-machine.md`, `use-case/`.

## 1. Tổng quan

```mermaid
flowchart LR
  FE[F-Work-fe] -->|HTTP + JWT| API[FWork.API]
  API <-->|SignalR| FE
  API --> S[FWork.Service]
  W[AiTaskWorker trong FWork.API] --> S
  S --> R[FWork.Repository] --> DB[(PostgreSQL + pgvector)]
  S --> F[(Nơi lưu file riêng tư)]
  S --> L[LLM API]
```

| Việc | Công nghệ |
|---|---|
| Runtime | .NET 10 |
| Database | PostgreSQL qua EF Core (Npgsql), viết truy vấn bằng LINQ, không viết SQL |
| Validate | FluentValidation |
| Xác thực | JWT access token ngắn hạn và refresh token |
| Realtime | SignalR |
| Tác vụ nền | `BackgroundService` |
| RAG | `pgvector` |
| Test | xUnit |

`pegaxus-be` dùng .NET 8, phiên bản này đã hết hỗ trợ từ tháng 11/2026 nên F-Work dùng .NET 10 (LTS). Cách tổ chức code không đổi.

## 2. Cấu trúc solution

```text
F-Work-be/
├── FWork.API/             Tầng HTTP và nơi đăng ký DI
│   ├── Constants/
│   ├── Controllers/       Mỗi resource một controller
│   ├── Extensions/        ServiceCollectionExtensions, JwtExtensions
│   ├── Filters/
│   ├── Hubs/              SignalR
│   ├── Middleware/        GlobalExceptionHandlerMiddleware
│   ├── Models/            ApiResponse
│   └── Services/          Background worker
├── FWork.Service/         Luật nghiệp vụ, mỗi module một thư mục
│   ├── <Tên>Service/
│   ├── Common/            Hàm thuần dùng chung
│   └── Exceptions/
├── FWork.Repository/      EF Core
│   ├── Configurations/    Mỗi entity một file cấu hình
│   ├── Entities/
│   ├── Enum/
│   ├── Extensions/        Transaction, khóa dòng
│   └── Migrations/
└── FWork.Service.Test/    Test, mỗi module một thư mục
```

Phụ thuộc chỉ đi một chiều:

```text
FWork.API  ──►  FWork.Service  ──►  FWork.Repository  ──►  PostgreSQL
```

`FWork.Service` không bao giờ tham chiếu `FWork.API`. Việc chỉ tầng API làm được, ví dụ đẩy tin SignalR, thì khai báo interface ở Service và cài đặt ở API: `INotificationRealtimeService` do `SignalRNotificationRealtimeService` cài đặt.

**Không dùng** repository pattern, unit of work, MediatR hay CQRS. Service inject `AppDbContext` và viết LINQ trực tiếp. `FWork.Repository` là tên tầng chứa EF Core, không phải nơi viết các lớp `XxxRepository`.

## 3. Module trong FWork.Service

| Module | Trách nhiệm | UC |
|---|---|---|
| `AuthService` | Đăng ký, đăng nhập, refresh token, đăng xuất | 01, 02 |
| `JwtService` | Tạo và kiểm tra token | 02 |
| `AccountService` | Vai trò, khóa và mở khóa tài khoản | 05, 06, 28 |
| `CandidateProfileService` | Hồ sơ cá nhân | 03 |
| `VerificationService` | eKYC mô phỏng, duyệt xác minh | 04, 26 |
| `CompanyService` | Doanh nghiệp | 05 |
| `JobService` | Tạo, duyệt, đóng, tìm tin | 07, 08, 09, 27 |
| `CvService` | Tải lên, tách chữ, xóa CV | 10 |
| `FileStorageService` | Lưu và đọc file riêng tư | 10, 11 |
| `ApplicationService` | Nộp, sàng lọc, rút, đề nghị, lịch sử | 11–14, 17 |
| `AssessmentService` | Bài đánh giá | 15 |
| `InterviewService` | Lịch và nhận xét phỏng vấn | 16 |
| `NotificationService` | Lưu và đẩy thông báo | 18 |
| `AiTaskService` | Hàng đợi, thử lại, giới hạn lượt dùng | 19–24 |
| `LlmService` | Nơi duy nhất gọi LLM và tạo vector | 19–25 |
| `ScreeningService` | Phân tích hồ sơ cho Recruiter | 19 |
| `CandidateAiService` | Chấm CV, tự điền, cover letter, gợi ý, phỏng vấn thử | 20–24 |
| `ChatbotService` | RAG trên tài liệu hướng dẫn | 25 |
| `ReportService` | Báo cáo vi phạm | 29 |

### Khuôn của một module

```text
JobService/
  IJobService.cs     Interface, lối vào duy nhất cho code khác
  Service.cs         sealed partial class Service: constructor và hàm nhỏ dùng chung
  Queries.cs         Phần khác của cùng class, mỗi file một nhóm use case
  Request.cs         static class Request  { DTO đầu vào }
  Response.cs        static class Response { DTO đầu ra }
  Validator/         FluentValidation
```

- `Request.cs` và `Response.cs` luôn là **hai file riêng**, kể cả khi module chỉ có một DTO. Không gộp vào một file như `Contracts.cs` hay `Dtos.cs`.
- `Service.cs` chỉ chứa class `Service`. DTO, interface và validator nằm ở file của chúng như khuôn trên.
- Module không có dữ liệu vào thì không cần `Request.cs` và `Validator/`. `Queries.cs` chỉ tách ra khi `Service.cs` quá khoảng 300 dòng.

Mọi module có class tên `Service`, nên khi dùng thì đặt alias:

```csharp
using Jobs = FWork.Service.JobService;
// Jobs.IJobService, Jobs.Request.CreateRequest
```

## 4. Dependency Injection và LINQ

Đăng ký trong `FWork.API/Extensions/ServiceCollectionExtensions.cs`, mỗi nhóm một hàm:

```csharp
public static IServiceCollection AddJobModule(this IServiceCollection services)
{
    services.AddScoped<Jobs.IJobService, Jobs.Service>();
    return services;
}
```

- Service dùng `AppDbContext` phải là `Scoped`. Không tự `new Service(...)` ngoài test.
- Worker là singleton nên phải tạo scope bằng `IServiceScopeFactory` cho mỗi tác vụ, không inject `AppDbContext` vào constructor.
- Module này gọi module khác qua interface.

Ví dụ service với LINQ:

```csharp
public sealed partial class Service(AppDbContext db) : IJobService
{
    public async Task<Response.JobDetail> GetPublishedAsync(Guid jobId, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        return await db.Jobs
            .AsNoTracking()
            .Where(j => j.JobId == jobId && j.Status == JobStatus.PUBLISHED && j.Deadline > now)
            .Select(j => new Response.JobDetail { JobId = j.JobId, Title = j.Title })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("Job not found.", "JOB_NOT_FOUND");
    }
}
```

- Truy vấn chỉ đọc: `AsNoTracking()` và `Select` thẳng ra DTO. Không trả entity ra ngoài API.
- Lọc và phân trang trong database: `ToListAsync` gọi cuối cùng.
- Tránh truy vấn trong vòng lặp.
- Luôn truyền `CancellationToken`.

### Không viết SQL

Không dùng `FromSql`, `SqlQuery`, `ExecuteSql` hay `NpgsqlCommand`, **kể cả trong test**. Những việc hay bị viết bằng SQL đều có cách làm bằng EF Core:

| Cần làm | Cách viết |
|---|---|
| Sửa, xóa nhiều dòng một lúc | `ExecuteUpdateAsync`, `ExecuteDeleteAsync` |
| Khóa dòng (`FOR UPDATE`) | Các hàm `Lock...Async` trong `DatabaseExtensions`, xem mục 12 |
| Worker nhận việc (`SKIP LOCKED`) | `ExecuteUpdateAsync` kèm điều kiện trạng thái, xem mục 8 |
| Tìm đoạn gần nghĩa nhất bằng `pgvector` | `OrderBy(k => k.Embedding.CosineDistance(vector))` của gói `Pgvector.EntityFrameworkCore` |
| Tạo và xóa database riêng cho test | `MigrateAsync`, `EnsureDeletedAsync` |

Ngoại lệ: `HasCheckConstraint`, `HasFilter`, `HasDefaultValueSql` trong `Configurations/` và migration do EF sinh ra, vì EF chỉ nhận chuỗi SQL ở những chỗ đó.

## 5. Tầng API

Controller chỉ làm ba việc: nhận request, gọi **một** hàm service, bọc kết quả. Không có LINQ, không có luật nghiệp vụ.

- Route: `/api/v1/<danh-tu-so-nhieu>`, ví dụ `/api/v1/jobs`.
- Controller kế thừa `ApiControllerBase`, có sẵn `AccountId`, `Success(...)`, `SuccessCreated(...)`.
- Mọi response cùng một khuôn: `isSuccess`, `code`, `errorCode`, `message`, `value`, `errors`, `traceId`, `timestamp`.
- `errorCode` viết `UPPER_SNAKE_CASE` và không đổi tên sau khi FE đã dùng.

Service ném exception, `GlobalExceptionHandlerMiddleware` đổi thành mã HTTP:

| Exception | HTTP | Khi nào |
|---|---|---|
| `BadRequestException`, `FieldValidationException` | 400 | Dữ liệu sai |
| `UnauthorizedException` | 401 | Chưa đăng nhập, hết phiên |
| `ForbiddenException` | 403 | Không có vai trò |
| `NotFoundException` | 404 | Không có, hoặc thuộc về người khác |
| `ConflictException` | 409 | Trùng, sai trạng thái, bị người khác đổi trước |
| `UnprocessableEntityException` | 422 | Vi phạm luật nghiệp vụ khác |
| `TooManyRequestsException` | 429 | Hết lượt dùng |
| `LlmException` | 503 | Gọi LLM lỗi, quá thời gian chờ hoặc câu trả lời sai khuôn |
| Lỗi khác | 500 | Trả câu chung, chi tiết chỉ nằm trong log |

## 6. Phân quyền khi một tài khoản có hai vai trò

1. Vai trò lưu ở bảng `AccountRole`, JWT chứa **tất cả** vai trò. Không có "vai trò đang chọn" trên server.
2. Endpoint khai báo policy: `CandidatePolicy`, `RecruiterPolicy`, `AdminPolicy`. Đây là lớp kiểm tra vai trò.
3. Service luôn lọc theo chủ sở hữu ngay trong truy vấn. Đây là lớp kiểm tra quyền sở hữu:

```csharp
db.Applications.Where(a => a.ApplicationId == id && a.Job.Company.OwnerAccountId == accountId)
```

4. Endpoint của hai vai trò tách riêng, ví dụ `/api/v1/candidate/applications` và `/api/v1/recruiter/applications`, dùng DTO khác nhau.
5. Khi nộp hồ sơ, từ chối nếu tin thuộc doanh nghiệp của chính tài khoản đó (BR-004).
6. Trạng thái khóa, eKYC và xác minh doanh nghiệp đọc từ database, không tin vào JWT, vì chúng có thể đổi khi token còn hạn (BR-006, UC-26/AC-1).
7. Vừa mở vai trò Recruiter thì cấp lại token để có vai trò mới.

## 7. Đường đi của một CV

```mermaid
sequenceDiagram
  actor C as Ứng viên
  participant A as API
  participant D as PostgreSQL
  participant F as Nơi lưu file
  participant W as AiTaskWorker
  participant L as LLM
  actor R as Recruiter

  C->>A: Tải CV lên (PDF)
  A->>A: Kiểm tra quyền, dung lượng, loại file thật
  A->>F: Lưu với tên ngẫu nhiên
  A->>D: Lưu thông tin và chữ tách từ CV
  C->>A: Nộp hồ sơ, đồng ý dùng AI
  A->>D: Một transaction: hồ sơ, lịch sử, thông báo, AiTask QUEUED
  A-->>C: Nộp thành công
  A-->>R: SignalR: có hồ sơ mới
  W->>D: Nhận AiTask, chuyển PROCESSING
  W->>W: Che thông tin định danh
  W->>L: Yêu cầu của tin + nội dung CV
  L-->>W: JSON
  W->>W: Kiểm tra khuôn và đoạn trích
  W->>D: Lưu kết quả, SUCCEEDED, thông báo
  W-->>R: SignalR: đã phân tích xong
  R->>A: Xem hồ sơ
  A->>D: Kiểm tra quyền, ghi nhật ký truy cập
  A-->>R: CV và kết quả AI
```

## 8. Tác vụ AI chạy nền

Hàng đợi là bảng `AiTask` trong PostgreSQL: loại, trạng thái, dữ liệu vào, kết quả, số lần thử, thời điểm chạy tiếp, lỗi. Không cần thêm Redis hay RabbitMQ.

- Tạo `AiTask` **cùng transaction** với việc nghiệp vụ, nên không có chuyện hồ sơ được lưu mà tác vụ bị mất.
- Worker chọn một việc `QUEUED` rồi nhận bằng `ExecuteUpdateAsync` kèm điều kiện trạng thái, để hai worker không nhận cùng một việc:

```csharp
var claimed = await db.AiTasks
    .Where(t => t.AiTaskId == id && t.Status == AiTaskStatus.QUEUED)
    .ExecuteUpdateAsync(s => s
        .SetProperty(t => t.Status, AiTaskStatus.PROCESSING)
        .SetProperty(t => t.StartedAt, now), ct);
// 1: nhận được. 0: worker khác đã nhận trước, chọn việc khác.
```

- Nhận việc xong thì commit ngay, rồi mới gọi LLM. **Không giữ transaction trong lúc chờ LLM.**
- `LlmException.IsTransient` là `true` (lỗi mạng, quá thời gian chờ, `429`, `5xx`, câu trả lời sai khuôn): thử lại tối đa 3 lần, khoảng chờ tăng dần. Là `false` (sai API key, request sai): `FAILED` ngay.
- Tác vụ `PROCESSING` quá 5 phút được đưa về `QUEUED`.
- Trước khi gọi LLM, kiểm tra lại đồng ý dùng AI còn hiệu lực và hồ sơ chưa bị rút.

FE biết tiến độ qua SignalR. Khi mở lại trang, FE gọi API lấy trạng thái.

## 9. Gọi LLM an toàn

`LlmService` là nơi duy nhất gọi nhà cung cấp, sau interface `ILlmService`. Nhờ đó test dùng được bản giả và đổi nhà cung cấp chỉ sửa một chỗ. Cấu hình `Llm:Provider` chọn bản thật (`Gemini`) hoặc bản giả (`Fake`).

| Rủi ro | Cách hạn chế |
|---|---|
| Trả lời sai | Bắt buộc JSON đúng khuôn. Mỗi nhận định có đoạn trích, server tìm lại trong CV, không thấy thì bỏ |
| Thiếu công bằng | Che thông tin định danh, không có điểm tổng, không sắp xếp theo AI |
| Chỉ dẫn chèn trong CV | Đặt CV vào khối dữ liệu riêng, LLM không có công cụ hay quyền gọi API, gắn cờ câu đáng ngờ |
| Kết luận quá mức | Chỉ có `EVIDENCE_FOUND`, `PARTIAL`, `NOT_MENTIONED` |
| Lộ dữ liệu | Không gửi eKYC, không log prompt có nội dung CV, gọi Gemini với `store=false`. Gói miễn phí cho Google đọc và dùng lại nội dung, nên chỉ gửi CV giả |

Chống chèn chỉ dẫn không thể đạt 100%. Lớp bảo vệ chắc chắn nhất là **AI không có quyền làm gì**: module AI không được gọi hàm đổi trạng thái của `ApplicationService`.

## 10. RAG cho chatbot

**Chuẩn bị (chạy khi tài liệu hướng dẫn đổi):** đọc file Markdown → chia đoạn theo tiêu đề → tạo vector → lưu vào bảng `KnowledgeChunk` kèm tên tài liệu.

**Khi có câu hỏi:** tạo vector cho câu hỏi → lấy 5 đoạn gần nhất bằng `pgvector` → không đoạn nào đủ gần thì trả lời chưa có thông tin → gửi các đoạn và câu hỏi cho LLM → trả lời kèm nguồn.

- Câu hỏi và tài liệu phải dùng cùng một mô hình tạo vector. Đổi mô hình thì tạo lại toàn bộ.
- Ngưỡng "đủ gần" chọn bằng cách thử khoảng 20 câu hỏi mẫu.
- Chỉ nạp tài liệu hướng dẫn cho người dùng, không nạp CV hay tài liệu nội bộ của nhóm.

## 11. Thông báo

1. Trong cùng transaction với việc đổi trạng thái: lưu `Notification`.
2. Sau khi commit: đẩy SignalR qua `/hubs/notifications` tới đúng `AccountId`.
3. Đẩy lỗi thì chỉ ghi log. Thông báo đã nằm trong database nên không mất.

## 12. Database

- Mỗi entity có một file trong `Configurations/` dùng `IEntityTypeConfiguration<T>`. Không cấu hình trong `AppDbContext`.
- Bảng PascalCase, cột snake_case. Thời gian lưu UTC, FE đổi sang giờ Việt Nam.
- Enum trong code và API viết `UPPER_SNAKE_CASE`, giống state machine.
- Đổi trạng thái hồ sơ: mở transaction → khóa dòng → đọc lại trạng thái → kiểm tra bước chuyển → sửa → ghi lịch sử và thông báo → commit.
- Khóa dòng bằng `LockApplicationAsync`, `LockJobAsync`, `LockAccountByEmailAsync`. Bảng khác dùng `LockRowsAsync` với khóa chính. Gọi sau khi mở transaction và **trước khi đọc**, nếu không sẽ kiểm tra trên dữ liệu cũ:

```csharp
await using var tx = await db.BeginTransactionIfRelationalAsync(ct);
var companies = db.Companies.Where(c => c.OwnerAccountId == ownerId);
await db.LockRowsAsync(companies, c => c.CompanyId, ct);
var company = await companies.SingleOrDefaultAsync(ct);
```

- Ràng buộc trùng lặp đặt ở database: unique index cho email (chữ thường), mã số thuế, và hồ sơ chưa rút theo cặp ứng viên và tin.
- Không sửa migration đã merge, tạo migration mới. Hai người không tạo migration cùng lúc.

Entity dự kiến: `Account`, `AccountRole`, `RefreshToken`, `CandidateProfile`, `IdentityVerification`, `Company`, `Job`, `JobRequirement`, `Cv`, `Application`, `ApplicationStatusHistory`, `Assessment`, `Interview`, `Offer`, `Notification`, `AiConsent`, `AiTask`, `KnowledgeChunk`, `Report`, `AccessLog`. ERD chính thức nằm trong `F-Work-document/database/`.

## 13. Test

Ưu tiên test những chỗ sai là hỏng: chuyển trạng thái, phân quyền hai vai trò, che thông tin định danh, kiểm tra đoạn trích AI. Dùng `FakeLlmService`, test không gọi LLM thật.

EF InMemory không kiểm tra unique index và khóa dòng. Các luật dựa vào chúng (nộp hai lần, hai worker) phải test với PostgreSQL thật: dùng `[PostgresFact]` thay cho `[Fact]`.

## 14. Thêm một API mới

1. Đọc UC và BR, thống nhất API trong `api-contract/`.
2. Viết DTO vào trong `Request.cs`, DTO ra trong `Response.cs` (hai file riêng, xem mục 3) và validator.
3. Thêm hàm vào interface, viết trong service bằng LINQ (không SQL, xem mục 4), có kiểm tra quyền sở hữu.
4. Thêm action vào controller với policy đúng.
5. Đăng ký DI nếu là service mới.
6. Viết test, chạy các ST liên quan, tạo PR.

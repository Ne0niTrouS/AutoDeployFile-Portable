# แผน: เลือก Restore เฉพาะไฟล์ (Selective Restore)

> **สถานะ (อัปเดต): ทำบน `main` ใหม่หลัง merge PR #1**
>
> PR #1 ที่ merge เข้า `main` ระหว่างทาง ทำ restore point ไว้แล้ว และดีกว่า Phase 2 ในแผนนี้: บันทึกก่อนเริ่มและหลังทุกไฟล์ (รอดแม้โปรแกรมดับ), ตรวจไฟล์ที่ถูกแก้ด้วย SHA-256, ตรวจ Deploy ที่ค้าง, Auto restore และ Restore History จึง**ไม่ทำ Phase 2 ของแผนนี้** แล้วใช้ของ `main` ทั้งหมด
>
> สิ่งที่ PR นี้เพิ่มบน `main` คือ Phase 1 (เลือก Restore รายไฟล์) ที่ปรับให้ใช้ระบบของ `main`:
> - `RestoreService.RestoreAsync(point, selected, force)` ทำงานบน `DeployManifest` ใช้ `RestoredItems` ของ restore point เป็นสถานะ "Restored" และอ่านจากดิสก์ก่อนทุกครั้ง
> - ตรวจไฟล์ที่ถูกแก้ด้วย SHA-256 ของ `main` (ไม่ใช่ขนาดและเวลาแก้ไขตามข้อ 3.1) และมีตัวเลือก force
> - สถานะ Pending/Restored/Failed/Skipped และการติ๊กอยู่ในคลาส UI `RestoreChoice` ไม่ได้เก็บใน `DeployedItem` (ยังเป็น record เหมือนเดิม)
> - หน้าต่างเลือกไฟล์ใช้ได้ทั้งจากหน้าต่างผลลัพธ์และ Restore History ของ `main` และใน History ไฟล์ที่ Deploy ใหม่กว่า (ที่ยังไม่ถูก Restore) เขียนซ้ำจะไม่ถูกติ๊ก (`RestorePointService.SupersededBy`)
>
> ส่วนด้านล่างคือแผนเดิมก่อนปรับ เก็บไว้เป็นบันทึก

## 1. สภาพปัจจุบัน

| ส่วน | พฤติกรรมตอนนี้ |
|---|---|
| `DeployService` | บันทึก `DeployedItem(RelativePath, Destination, Existed, BackupPath)` ลง `DeployResult.Restorable` หลังเขียนไฟล์สำเร็จแล้วเท่านั้น (เก็บไว้ในหน่วยความจำ) |
| `RestoreService.RestoreAsync(DeployResult)` | Restore **ทุกรายการ** ใน `Restorable` ย้อนลำดับ แล้วลบโฟลเดอร์ใน `DirectoriesToCreate` ที่ว่าง |
| `DeployResultWindow` | ปุ่ม **Restore Target** โผล่เฉพาะตอนมี Error หรือ Cancel, กดได้ครั้งเดียวแล้วซ่อน |
| `ZipService.RestoreAsync` | แตก ZIP ไปไฟล์ `.restoretmp` แล้ว move ทับ (atomic) — ใช้ต่อได้เลย |

ข้อจำกัดที่ต้องแก้:
1. เลือกไม่ได้ว่าจะ Restore ไฟล์ไหน — ได้ทั้งหมดหรือไม่ได้เลย
2. Restore ได้ครั้งเดียว ถ้าบางไฟล์ Error ก็ลองใหม่เฉพาะไฟล์นั้นไม่ได้
3. Deploy สำเร็จครบ → ไม่มีปุ่ม Restore แม้ว่าไฟล์ที่ Deploy ไปจะผิด
4. ไม่ตรวจว่าไฟล์ปลายทางถูกแก้ไขหลัง Deploy หรือไม่ ก่อนเขียนทับ/ลบ

## 2. เป้าหมาย (Phase 1)

- ผู้ใช้เปิดหน้าต่างเลือกไฟล์ เห็นรายการทุกไฟล์ที่ Deploy นี้เขียนลงไป แล้วติ๊กเลือกเฉพาะไฟล์ที่จะ Restore
- Restore ได้หลายรอบ: ไฟล์ที่ Restore แล้วจะเลือกซ้ำไม่ได้ ไฟล์ที่ Error เลือกลองใหม่ได้
- มีให้ใช้ทุกครั้งที่ไม่ใช่ Dry Run และ `Restorable.Count > 0` (รวม Deploy ที่สำเร็จครบด้วย)
- ความปลอดภัยเดิมยังอยู่ครบ: ไม่ลบ Backup ZIP, ไม่แตะไฟล์ที่ Deploy นี้ไม่ได้เขียน, ลบโฟลเดอร์เฉพาะที่ว่าง

นอกขอบเขต Phase 1: Restore ข้ามเซสชัน (หลังปิดโปรแกรม) — ดู Phase 2

## 3. การออกแบบ

### 3.1 Model

**`DeployedItem`** — เพิ่มสถานะและ fingerprint ของไฟล์ที่ Deploy ไป
```csharp
public sealed class DeployedItem : INotifyPropertyChanged
{
    public string RelativePath { get; init; }
    public string Destination { get; init; }
    public bool Existed { get; init; }
    public string? BackupPath { get; init; }
    public long DeployedSize { get; init; }              // ใหม่
    public DateTime DeployedWriteTimeUtc { get; init; }  // ใหม่
    public RestoreState State { get; set; }   // Pending | Restored | Failed | Skipped  (แจ้ง PropertyChanged)
    public bool IsSelected { get; set; }      // ผูกกับ CheckBox
    public string? LastError { get; set; }
    public string ActionText => Existed ? "Restore from backup" : "Remove new file";
}
```
เปลี่ยนจาก `record` เป็น class เพราะต้องผูก UI และเปลี่ยน state ได้ (โค้ดเดิมใช้ positional ctor ที่ `DeployService` จุดเดียว + เทสต์)

### 3.2 Service

```csharp
public Task<RestoreResult> RestoreAsync(DeployResult deployment, IEnumerable<DeployedItem> items,
                                        bool force = false, IProgress<...>? progress = null, CancellationToken ct = default)
// overload เดิม RestoreAsync(deployment) = Restore ทุกรายการที่ยัง Pending/Failed  → เทสต์เดิมผ่านเหมือนเดิม
```
กติกา:
- กรองเฉพาะรายการที่อยู่ใน `deployment.Restorable` และ `State != Restored` (กันเรียกซ้ำ)
- เรียง **ย้อนตามลำดับใน `Restorable`** ไม่ใช่ลำดับที่ผู้ใช้เลือก
- **ตรวจ drift**: ถ้าไฟล์ปลายทางขนาด/เวลาแก้ไขไม่ตรงกับตอน Deploy → ไม่ทำ, ใส่ `RestoreResult.Skipped` พร้อมเหตุผล "แก้ไขหลัง Deploy" (เว้นแต่ `force`)
- ไฟล์ใหม่ที่หายไปแล้ว → ถือว่าสำเร็จ (ไม่ใช่ Error) เพราะผลลัพธ์ตรงกับที่ต้องการ
- สำเร็จ → `State = Restored`; Error → `State = Failed`, `LastError = ...`
- ลบโฟลเดอร์ว่าง: ตรวจ `DirectoriesToCreate` ทั้งหมดของ Deploy นั้นเหมือนเดิม และลบเฉพาะโฟลเดอร์ที่ว่าง (ตอนลงมือทำ ตัดการจำกัดเฉพาะโฟลเดอร์ของรายการในรอบนี้ออก เพราะเงื่อนไข "ว่างเท่านั้น" ก็ปลอดภัยพอแล้ว และยังเก็บกวาดโฟลเดอร์ว่างที่ Deploy สร้างไว้ให้ไฟล์ที่ Deploy ไม่สำเร็จได้ด้วย)
- Log: เพิ่มบรรทัด `Selected: n of m` และ `SKIPPED (modified since deploy)`

`RestoreResult` เพิ่ม `List<(string File, string Reason)> Skipped`

### 3.3 UI

**`DeployResultWindow`**
- ปุ่มเปลี่ยนชื่อเป็น **Restore Files...** แสดงเมื่อ `!DryRun && Restorable.Count > 0`
- สีส้มเด่นเมื่อมี Error/Cancel; สีปกติ (SecondaryButton) เมื่อสำเร็จครบ
- ไม่ซ่อนปุ่มหลังใช้ จะ disable ก็ต่อเมื่อทุกรายการ `Restored`

**`RestoreSelectionWindow` (ใหม่)**
```
┌ Restore Files ─────────────────────────────────────────────┐
│ [ค้นหา…]  [เลือกทั้งหมด] [ไม่เลือก] [เลือกที่ Error]        │
│ ☑ │ Path              │ Action              │ Backup │ State │
│ ☑ │ bin\app.dll       │ Restore from backup │ app_…  │Pending│
│ ☐ │ config\new.json   │ Remove new file     │   —    │Restored│ (disabled)
│ ...                                                         │
│ เลือก 3 ไฟล์: Restore จาก backup 2, ลบไฟล์ใหม่ 1             │
│ ☐ เขียนทับแม้ไฟล์ถูกแก้หลัง Deploy                           │
│                                   [Restore Selected] [Close]│
└─────────────────────────────────────────────────────────────┘
```
- ค่าเริ่มต้น: ติ๊กทุกรายการที่ยังไม่ Restored
- ยืนยันด้วย MessageBox ก่อนทำ (ข้อความแบบเดิม แต่นับเฉพาะที่เลือก)
- ระหว่าง Restore ปิดการแก้ไข checkbox/ปุ่ม, แสดง progress
- เสร็จแล้วอัปเดต State ในตาราง + ส่งสรุปกลับไปต่อหัว `DetailsBox` ของหน้าต่างผลลัพธ์

## 4. ลำดับงาน (แต่ละข้อเป็นคอมมิตแยก, เขียนเทสต์ก่อน)

1. **Model**: แปลง `DeployedItem` เป็น class + State/IsSelected/fingerprint; `DeployService` เก็บขนาดและเวลาหลัง copy; ปรับเทสต์เดิมให้คอมไพล์ผ่าน
2. **Service**: overload `RestoreAsync(deployment, items, force)` + Skipped + กันซ้ำ + ลบโฟลเดอร์ตามขอบเขต
3. **Tests** (เพิ่มใน `AutoDeployFilePortable.Tests/Program.cs`):
   - Restore เฉพาะ 1 จาก 3 ไฟล์ → อีก 2 ไฟล์ยังเป็นเนื้อหาใหม่
   - Restore รอบสอง เลือกไฟล์ที่ Restored แล้ว → ไม่ทำซ้ำ ไม่ Error
   - ไฟล์ Error (ลบ backup ZIP ทิ้ง) → `Failed`; คืน ZIP แล้วลองใหม่ → `Restored`
   - ไฟล์ถูกแก้หลัง Deploy → `Skipped`; ใส่ `force` → Restore ได้
   - Restore ไฟล์ใหม่ไฟล์เดียวในโฟลเดอร์ที่ยังมีไฟล์ Deploy อื่น → โฟลเดอร์ยังอยู่
   - ลำดับ: เลือกไม่เรียง ยังทำย้อนลำดับ Deploy
4. **UI**: `RestoreSelectionWindow` (XAML + code-behind, ใช้ style `AccentButton`/`SecondaryButton` เดิม — ควรย้ายไป `App.xaml` เพื่อใช้ร่วม)
5. **ต่อ `DeployResultWindow`**: เงื่อนไขปุ่มใหม่, เปิดหน้าต่างเลือก, รับผลกลับ
6. **README**: อัปเดตหัวข้อ Restoring
7. ทดสอบมือบน Windows: Deploy ปกติ / Error / Cancel / Restore ทีละส่วน (WPF รันบนคอนเทนเนอร์ Linux ไม่ได้)

## 5. Phase 2 (ทางเลือก): Restore ข้ามเซสชัน

- เขียน manifest `Logs\YYYYMMDD\Deploy_*.restore.json` (รายการ `DeployedItem` + `DirectoriesToCreate` + target) คู่กับ log ทุกครั้ง และอัปเดต State หลัง Restore
- เมนู **Restore History…** ในหน้าหลัก: เลือก Deploy เก่า → เปิด `RestoreSelectionWindow` ตัวเดิม
- ความเสี่ยงที่ต้องจัดการ: Deploy ที่ใหม่กว่าเขียนไฟล์เดียวกันไปแล้ว — การตรวจ drift (ข้อ 3.2) กันได้ส่วนใหญ่, ควรเตือนถ้ามี manifest ใหม่กว่าที่แตะ path เดียวกัน

## 6. คำถามที่ต้องตัดสินใจ

1. เปิดให้ Restore หลัง Deploy ที่สำเร็จครบด้วยไหม? (แผนนี้: **เปิด**)
2. ไฟล์ที่ถูกแก้หลัง Deploy: ข้ามเป็นค่าเริ่มต้น + ให้ติ๊ก force (แผนนี้) หรือเขียนทับเลย?
3. ต้องการ Phase 2 (Restore หลังปิดโปรแกรม) ในรอบนี้ด้วยไหม?

# ۰۶ — پنل والدین

`/ParentPortal`: فهرست فرزندان متصل (بر اساس `StudentGuardian` معتبر) و `/ParentPortal/Child/{id}`:
وضعیت تحصیلی، نمرات، حضور، برنامه هفتگی، شهریه (در صورت مجوز `CanViewFinance`).

کنترل دسترسی: والد فقط فرزندی را می‌بیند که لینک معتبر با سرپرستی او دارد (سناریوهای ۱۱ و ۱۲ آزمون
Phase 3: فرزند مجاز ۲۰۰، فرزند غیرمجاز مسدود). مجوزهای `CanViewEducation`/`CanViewFinance`/`CanPickup`
و اولویت تماس در `StudentGuardian` نگهداری می‌شوند.
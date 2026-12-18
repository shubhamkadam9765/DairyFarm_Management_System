# API request examples

## Create member
POST `/api/dairy-members`
```json
{
  "accountNumber": "245",
  "memberName": "Member name",
  "billType": "Cow"
}
```

## Upload statement
POST `/api/milk-statements/upload` as multipart/form-data:
- memberId: 1
- startDate: 2026-11-01
- endDate: 2026-11-10
- file: chairman-statement.jpg

## Save reviewed statement
PUT `/api/milk-statements/1/review`
```json
{
  "entries": [
    {
      "collectionDate": "2026-11-01",
      "morningLitres": 47.10,
      "morningFat": 4.6,
      "morningSnf": 8.3,
      "morningRate": 43.60,
      "morningAmount": 2053.56,
      "eveningLitres": 42.80,
      "eveningFat": 4.0,
      "eveningSnf": 8.5,
      "eveningRate": 43.00,
      "eveningAmount": 1840.40
    }
  ],
  "adjustments": [],
  "printedGrossAmount": 41625.32,
  "printedTotalDeduction": 959.20,
  "printedNetAmount": 40666.00
}
```
The example includes only one daily entry to illustrate the shape. For a full 10-day period, submit every daily row.

## Verify
POST `/api/milk-statements/1/verify`
```json
{
  "verifiedBy": "admin",
  "confirmPrintedFigures": true
}
```

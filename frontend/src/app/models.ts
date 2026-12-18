export interface DairyMember {
  memberId: number;
  accountNumber: string;
  memberName: string;
  billType?: string;
  isActive: boolean;
}

export interface MilkEntry {
  collectionDate: string;
  morningLitres: number | null;
  morningFat: number | null;
  morningSnf: number | null;
  morningRate: number | null;
  morningAmount: number | null;
  eveningLitres: number | null;
  eveningFat: number | null;
  eveningSnf: number | null;
  eveningRate: number | null;
  eveningAmount: number | null;
}

export interface MilkStatement {
  statementId: number;
  memberId: number;
  startDate: string;
  endDate: string;
  status: string;
  totalLitres?: number;
  printedGrossAmount?: number;
  printedTotalDeduction?: number;
  printedNetAmount?: number;
}

export interface ParsedMilkStatement {
  entries: MilkEntry[];
  printedGrossAmount?: number | null;
  printedTotalDeduction?: number | null;
  printedNetAmount?: number | null;
  filledCells: number;
  totalCells: number;
  warnings: string[];
}

export interface CalculationResult {
  morningTotalLitres: number;
  eveningTotalLitres: number;
  totalLitres: number;
  calculatedGrossAmount: number;
  calculatedNetAmount?: number;
  grossVariance?: number;
  netVariance?: number;
  warnings: string[];
}

export interface MonthlyReport {
  month: number;
  year: number;
  periods: Array<{
    statementId: number;
    period: string;
    totalLitres: number;
    printedGrossAmount: number;
    printedTotalDeduction: number;
    printedNetAmount: number;
    status: string;
  }>;
  monthlyTotalLitres: number;
  monthlyGrossAmount: number;
  monthlyDeductions: number;
  monthlyNetAmount: number;
}

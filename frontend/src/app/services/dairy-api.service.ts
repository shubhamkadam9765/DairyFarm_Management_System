import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import {
  CalculationResult, DairyMember, MilkEntry, MilkStatement, MonthlyReport, ParsedMilkStatement
} from '../models';

@Injectable({ providedIn: 'root' })
export class DairyApiService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api';

  getMembers(): Observable<DairyMember[]> {
    return this.http.get<DairyMember[]>(`${this.base}/dairy-members`);
  }

  createMember(value: { accountNumber: string; memberName: string; billType: string }): Observable<DairyMember> {
    return this.http.post<DairyMember>(`${this.base}/dairy-members`, value);
  }

  updateMember(id: number, value: { accountNumber: string; memberName: string; billType: string }): Observable<DairyMember> {
    return this.http.put<DairyMember>(`${this.base}/dairy-members/${id}`, value);
  }

  uploadStatement(memberId: number, startDate: string, endDate: string, file: File): Observable<{statementId: number; status: string; existing?: boolean}> {
    const body = new FormData();
    body.append('memberId', String(memberId));
    body.append('startDate', startDate);
    body.append('endDate', endDate);
    body.append('file', file, file.name);
    return this.http.post<{statementId: number; status: string; existing?: boolean}>(`${this.base}/milk-statements/upload`, body);
  }

  processOcr(id: number): Observable<{ statementId: number; status: string; message: string; rawJson: string; parsed?: ParsedMilkStatement }> {
    return this.http.post<{ statementId: number; status: string; message: string; rawJson: string; parsed?: ParsedMilkStatement }>(`${this.base}/milk-statements/${id}/process-ocr`, {});
  }

  getStatementDocument(id: number): Observable<Blob> {
    return this.http.get(`${this.base}/milk-statements/${id}/document`, { responseType: 'blob' });
  }

  getStatement(id: number): Observable<any> {
    return this.http.get(`${this.base}/milk-statements/${id}`);
  }

  saveReview(id: number, entries: MilkEntry[], gross: number | null, deductions: number | null, net: number | null): Observable<CalculationResult> {
    return this.http.put<CalculationResult>(`${this.base}/milk-statements/${id}/review`, {
      entries,
      adjustments: deductions === null ? [] : [{
        printedLabel: 'Total deduction from chairman statement',
        amount: deductions,
        lineGroup: 'Deduction',
        affectsNetPayment: true
      }],
      printedGrossAmount: gross,
      printedTotalDeduction: deductions,
      printedNetAmount: net
    });
  }

  verify(id: number, verifiedBy: string, confirmPrintedFigures: boolean): Observable<any> {
    return this.http.post(`${this.base}/milk-statements/${id}/verify`, {
      verifiedBy, confirmPrintedFigures
    });
  }

  deleteStatement(id: number): Observable<{ message: string; statementId: number }> {
    return this.http.delete<{ message: string; statementId: number }>(`${this.base}/milk-statements/${id}`);
  }

  searchStatements(memberId?: number, month?: number, year?: number): Observable<MilkStatement[]> {
    let params = new HttpParams();
    if (memberId) params = params.set('memberId', memberId);
    if (month) params = params.set('month', month);
    if (year) params = params.set('year', year);
    return this.http.get<MilkStatement[]>(`${this.base}/milk-statements`, { params });
  }

  getAnimals(): Observable<any[]> { return this.http.get<any[]>(`${this.base}/animals`); }
  animalSummary(): Observable<any> { return this.http.get<any>(`${this.base}/animals/summary`); }
  addAnimal(x: any): Observable<any> { return this.http.post(`${this.base}/animals`, x); }
  updateAnimalStatus(id: number, x: any): Observable<any> { return this.http.put(`${this.base}/animals/${id}/status`, x); }
  getFeedExpenses(): Observable<any[]> { return this.http.get<any[]>(`${this.base}/feed-expenses`); }
  addFeedExpense(x: any): Observable<any> { return this.http.post(`${this.base}/feed-expenses`, x); }
  getVeterinaryRecords(): Observable<any[]> { return this.http.get<any[]>(`${this.base}/veterinary-records`); }
  addVeterinaryRecord(x: any): Observable<any> { return this.http.post(`${this.base}/veterinary-records`, x); }
  getBreedingRecords(): Observable<any[]> { return this.http.get<any[]>(`${this.base}/breeding-records`); }
  addBreedingRecord(x: any): Observable<any> { return this.http.post(`${this.base}/breeding-records`, x); }
  getOtherExpenses(): Observable<any[]> { return this.http.get<any[]>(`${this.base}/other-expenses`); }
  addOtherExpense(x: any): Observable<any> { return this.http.post(`${this.base}/other-expenses`, x); }
  financeMonthly(month: number, year: number): Observable<any> {
    return this.http.get<any>(`${this.base}/finance/monthly`, { params: new HttpParams().set('month', month).set('year', year) });
  }
  financeSummary(from: string, to: string): Observable<any> {
    return this.http.get<any>(`${this.base}/finance/summary`, { params: new HttpParams().set('from', from).set('to', to) });
  }
  getMonthlyProfitLosses(): Observable<any[]> {
    return this.http.get<any[]>(`${this.base}/finance/monthly-records`);
  }
  saveMonthlyProfitLoss(x: any): Observable<any> {
    return this.http.post<any>(`${this.base}/finance/monthly-records`, x);
  }
  syncMonthlyProfitLosses(): Observable<any[]> {
    return this.http.post<any[]>(`${this.base}/finance/monthly-records/sync`, {});
  }
  deleteMonthlyProfitLoss(id: number): Observable<any> {
    return this.http.delete<any>(`${this.base}/finance/monthly-records/${id}`);
  }

  monthlyReport(month: number, year: number, memberId?: number): Observable<MonthlyReport> {
    let params = new HttpParams().set('month', month).set('year', year);
    if (memberId) params = params.set('memberId', memberId);
    return this.http.get<MonthlyReport>(`${this.base}/milk-reports/monthly`, { params });
  }
}

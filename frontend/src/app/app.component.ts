import { CommonModule } from '@angular/common';
import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse, HttpClient } from '@angular/common/http';
import { DomSanitizer, SafeResourceUrl, SafeUrl } from '@angular/platform-browser';
import { DairyApiService } from './services/dairy-api.service';
import { CalculationResult, DairyMember, MilkEntry, MilkStatement, MonthlyReport, ParsedMilkStatement } from './models';

type Section = 'overview' | 'members' | 'statements' | 'reports' | 'animals' | 'sold-animals' | 'previous-animals' | 'feed' | 'veterinary' | 'breeding' | 'finance';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [CommonModule, FormsModule],
  templateUrl: './app.component.html'
})
export class AppComponent implements OnInit, OnDestroy {
  private readonly api = inject(DairyApiService);
  private readonly loginHttp = inject(HttpClient);
  private readonly sanitizer = inject(DomSanitizer);

  section: Section = 'overview';
  token = localStorage.getItem('dairy_token') || '';
  loggedInUser = localStorage.getItem('dairy_user') || 'admin';
  authView: 'login' | 'register' = 'login';
  loginMode: 'otp' | 'password' = 'otp';
  loginForm = { username: 'admin', password: '' };
  registerForm = { fullName: '', email: '', mobileNumber: '', username: '', password: '', confirmPassword: '', captchaCode: '' };
  otpForm = { contact: '', captchaCode: '', otp: '' };
  otpSent = false;
  otpInfoMessage = '';
  captchaId = '';
  captchaImageUrl: SafeUrl | null = null;
  captchaBusy = false;
  loginError = '';
  loginBusy = false;
  ocrText = '';
  ocrBusy = false;
  ocrWarnings: string[] = [];
  autoFilledNotice = '';
  showOcrText = false;
  showDocumentPreview = true;
  documentPreviewUrl: SafeResourceUrl | null = null;
  documentIsPdf = false;
  private rawObjectUrl: string | null = null;
  members: DairyMember[] = [];
  statements: MilkStatement[] = [];
  selectedFile: File | null = null;
  statementId: number | null = null;
  statusMessage = '';
  errorMessage = '';
  busy = false;
  calculation: CalculationResult | null = null;
  report: MonthlyReport | null = null;

  editingMemberId: number | null = null;
  memberForm = { accountNumber: '', memberName: '', billType: 'गाय' };
  uploadForm = {
    memberId: 0,
    startDate: '2026-11-01',
    endDate: '2026-11-10'
  };
  reviewForm = {
    printedGrossAmount: null as number | null,
    printedTotalDeduction: null as number | null,
    printedNetAmount: null as number | null,
    verifiedBy: 'admin'
  };
  private static todayIso(): string {
    return new Date().toISOString().slice(0, 10);
  }
  private static daysAgoIso(days: number): string {
    const d = new Date();
    d.setDate(d.getDate() - days);
    return d.toISOString().slice(0, 10);
  }

  reportMonth = 11;
  reportYear = 2026;
  reportMemberId: number | null = null;
  financeMode: '30days' | 'monthly' = '30days';
  financeFrom = AppComponent.daysAgoIso(29);
  financeTo = AppComponent.todayIso();
  milk10Day1: number | null = 0;
  milk10Day2: number | null = 0;
  milk10Day3: number | null = 0;
  milk10Day1Label = '';
  milk10Day2Label = '';
  milk10Day3Label = '';
  milkCycleLabel = '';
  financeDatesEdited = false;
  monthlyLedgers: any[] = [];
  ledgerMonth = new Date().getMonth() + 1;
  ledgerYear = new Date().getFullYear();
  ledgerNotes = '';
  ledgerPeriodEdited = false;
  readonly monthOptions = [
    { value: 1, label: '01 - जानेवारी' }, { value: 2, label: '02 - फेब्रुवारी' },
    { value: 3, label: '03 - मार्च' }, { value: 4, label: '04 - एप्रिल' },
    { value: 5, label: '05 - मे' }, { value: 6, label: '06 - जून' },
    { value: 7, label: '07 - जुलै' }, { value: 8, label: '08 - ऑगस्ट' },
    { value: 9, label: '09 - सप्टेंबर' }, { value: 10, label: '10 - ऑक्टोबर' },
    { value: 11, label: '11 - नोव्हेंबर' }, { value: 12, label: '12 - डिसेंबर' }
  ];
  animals: any[] = [];
  feedExpenses: any[] = [];
  veterinaryRecords: any[] = [];
  breedingRecords: any[] = [];
  otherExpenses: any[] = [];
  finance: any = null;
  animalForm: any = { animalCode:'', name:'', animalType:'Cow', breed:'', dateOfBirth:'', purchaseDate:'', purchasePrice:null, notes:'' };
  soldMode: 'existing' | 'direct' = 'existing';
  soldForm: any = { animalId:0, exitDate: AppComponent.todayIso(), salePrice:null, notes:'', animalCode:'', name:'', animalType:'Cow', breed:'' };
  feedForm: any = { expenseDate: AppComponent.todayIso(), feedName:'', quantityKg:0, pricePerKg:0, notes:'' };
  vetForm: any = { animalId:0, treatmentDate: AppComponent.todayIso(), doctorName:'', diagnosis:'', medicineDetails:'', medicineCost:0, doctorFee:0, notes:'' };
  breedingForm: any = { animalId:0, aiDate: AppComponent.todayIso(), semenCompany:'', bullId:'', semenBatchNumber:'', isPregnant:null, pregnancyConfirmedDate:'', expectedCalvingDate:'', actualCalvingDate:'', calvingNotes:'' };
  otherForm: any = { expenseDate: AppComponent.todayIso(), category:'Other', description:'', amount:0, notes:'' };
  animalSummary: any = null;
  entries: MilkEntry[] = [];
  sabhasadAvatarUrl = localStorage.getItem('sabhasad_avatar_url') || 'assets/sabhasad-avatar.jpg';

  get sabhasadAvatarTitle(): string {
    const name = this.members[0]?.memberName || this.loggedInUser || 'सभासद';
    return `${name} · प्रोफाइल फोटो बदलण्यासाठी क्लिक करा`;
  }
  onSabhasadAvatarSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const reader = new FileReader();
    reader.onload = () => {
      const dataUrl = String(reader.result || '');
      if (!dataUrl) return;
      this.sabhasadAvatarUrl = dataUrl;
      try { localStorage.setItem('sabhasad_avatar_url', dataUrl); } catch { /* quota fallback */ }
      this.statusMessage = 'सभासद प्रोफाइल फोटो अद्ययावत झाला.';
    };
    reader.readAsDataURL(file);
    input.value = '';
  }

  get userBadge(): string {
    const u = (this.loggedInUser || 'A').trim();
    return /^\d+$/.test(u) ? u.slice(-2) : u.slice(0, 1).toUpperCase();
  }

  switchAuthView(view: 'login' | 'register'): void {
    this.authView = view;
    this.loginError = '';
    this.otpInfoMessage = '';
    this.otpForm.captchaCode = '';
    this.registerForm.captchaCode = '';
    this.loadCaptcha();
  }

  switchLoginMode(mode: 'otp' | 'password'): void {
    this.loginMode = mode;
    this.loginError = '';
    this.otpInfoMessage = '';
    this.otpForm.captchaCode = '';
    this.loadCaptcha();
  }

  loadCaptcha(): void {
    this.captchaBusy = true;
    this.loginHttp.get<{ captchaId: string; imageDataUrl: string }>('/api/auth/captcha').subscribe({
      next: r => {
        this.captchaId = r.captchaId;
        this.captchaImageUrl = this.sanitizer.bypassSecurityTrustUrl(r.imageDataUrl);
        this.captchaBusy = false;
      },
      error: () => {
        this.captchaBusy = false;
      }
    });
  }

  register(): void {
    this.loginError = '';
    this.otpInfoMessage = '';
    const fullName = this.registerForm.fullName.trim();
    const email = this.registerForm.email.trim();
    const mobileNumber = this.registerForm.mobileNumber.trim();
    const username = this.registerForm.username.trim();
    const password = this.registerForm.password;
    const captchaCode = this.registerForm.captchaCode.trim();

    if (fullName.length < 2) { this.loginError = 'कृपया तुमचे पूर्ण नाव टाका.'; return; }
    if (!email || !email.includes('@')) { this.loginError = 'कृपया वैध ईमेल पत्ता टाका.'; return; }
    if (!mobileNumber) { this.loginError = 'कृपया १० अंकी मोबाईल नंबर टाका.'; return; }
    if (username.length < 3) { this.loginError = 'वापरकर्तानाव किमान ३ अक्षरांचे असावे.'; return; }
    if (password.length < 6) { this.loginError = 'पासवर्ड किमान ६ अक्षरांचा असावा.'; return; }
    if (password !== this.registerForm.confirmPassword) { this.loginError = 'दोन्ही पासवर्ड जुळत नाहीत.'; return; }
    if (!this.captchaId || !captchaCode) { this.loginError = 'कृपया कॅप्चा कोड भरा.'; return; }

    this.loginBusy = true;
    this.loginHttp.post<{ message: string; username: string; email: string; mobileNumber: string }>('/api/auth/register', {
      fullName,
      email,
      mobileNumber,
      username,
      password,
      captchaId: this.captchaId,
      captchaCode
    }).subscribe({
      next: r => {
        this.loginBusy = false;
        this.authView = 'login';
        this.otpSent = false;
        this.otpForm = { contact: r.email || email, captchaCode: '', otp: '' };
        this.loginForm = { username: r.username || username, password: '' };
        this.registerForm = { fullName: '', email: '', mobileNumber: '', username: '', password: '', confirmPassword: '', captchaCode: '' };
        this.otpInfoMessage = r.message || 'नोंदणी यशस्वी झाली! कृपया आता लॉगिन करा.';
        this.loadCaptcha();
      },
      error: e => {
        this.loginBusy = false;
        this.loginError = e.error?.message || 'नोंदणी अयशस्वी. कृपया तपशील तपासा.';
        this.registerForm.captchaCode = '';
        this.loadCaptcha();
      }
    });
  }

  requestOtp(): void {
    this.loginError = '';
    this.otpInfoMessage = '';
    const contact = this.otpForm.contact.trim();
    const captchaCode = this.otpForm.captchaCode.trim();
    if (!contact) { this.loginError = 'कृपया नोंदणीकृत ईमेल पत्ता किंवा मोबाईल नंबर टाका.'; return; }
    if (!this.captchaId || !captchaCode) { this.loginError = 'कृपया कॅप्चा कोड भरा.'; return; }

    this.loginBusy = true;
    this.loginHttp.post<{ message: string; contact: string }>('/api/auth/request-otp', {
      contact,
      captchaId: this.captchaId,
      captchaCode
    }).subscribe({
      next: r => {
        this.loginBusy = false;
        this.otpSent = true;
        this.otpForm.contact = r.contact || contact;
        this.otpForm.captchaCode = '';
        this.otpForm.otp = '';
        this.otpInfoMessage = r.message;
      },
      error: e => {
        this.loginBusy = false;
        this.loginError = e.error?.message || 'OTP पाठवता आला नाही. कृपया पुन्हा प्रयत्न करा.';
        this.otpForm.captchaCode = '';
        this.loadCaptcha();
      }
    });
  }

  verifyOtp(): void {
    this.loginError = '';
    const contact = this.otpForm.contact.trim();
    const otp = this.otpForm.otp.trim();
    if (!/^\d{6}$/.test(otp)) { this.loginError = 'कृपया ६ अंकी वैध OTP टाका.'; return; }

    this.loginBusy = true;
    this.loginHttp.post<{ token: string; username: string }>('/api/auth/verify-otp', {
      contact,
      otp
    }).subscribe({
      next: r => {
        this.completeLogin(r.token, r.username || contact);
        this.otpForm = { contact: '', captchaCode: '', otp: '' };
        this.otpSent = false;
        this.otpInfoMessage = '';
      },
      error: e => {
        this.loginBusy = false;
        this.loginError = e.error?.message || 'OTP पडताळणी अयशस्वी.';
      }
    });
  }

  resetOtpFlow(): void {
    this.otpSent = false;
    this.otpForm.otp = '';
    this.otpForm.captchaCode = '';
    this.otpInfoMessage = '';
    this.loginError = '';
    this.loadCaptcha();
  }

  login(): void {
    this.loginError = '';
    const captchaCode = this.otpForm.captchaCode.trim();
    if (!this.captchaId || !captchaCode) {
      this.loginError = 'कृपया कॅप्चा कोड भरा.';
      return;
    }
    this.loginBusy = true;
    this.loginHttp.post<{ token: string; username: string }>('/api/auth/login', {
      ...this.loginForm,
      captchaId: this.captchaId,
      captchaCode
    }).subscribe({
      next: r => {
        this.completeLogin(r.token, r.username || this.loginForm.username);
        this.loginForm.password = '';
        this.otpForm.captchaCode = '';
      },
      error: e => {
        this.loginError = e.error?.message || 'लॉगिन अयशस्वी. तपशील तपासा.';
        this.loginBusy = false;
        this.otpForm.captchaCode = '';
        this.loadCaptcha();
      }
    });
  }

  private completeLogin(token: string, username: string): void {
    localStorage.setItem('dairy_token', token);
    localStorage.setItem('dairy_user', username);
    this.token = token;
    this.loggedInUser = username;
    this.loginBusy = false;
    this.clearMessages();
    this.loadOverviewSummary();
    if (this.section !== 'overview' && this.section !== 'members' && this.section !== 'statements') {
      this.setSection(this.section);
    }
  }

  logout(): void {
    localStorage.removeItem('dairy_token');
    localStorage.removeItem('dairy_user');
    this.token = '';
    this.loggedInUser = 'admin';
    this.authView = 'login';
    this.loginError = '';
    this.otpSent = false;
    this.otpInfoMessage = '';
    this.otpForm.captchaCode = '';
    this.clearMessages();
    this.loadCaptcha();
  }

  ngOnInit(): void {
    if (!this.token) {
      this.loadCaptcha();
      return;
    }
    this.loadOverviewSummary();
  }

  ngOnDestroy(): void {
    this.clearDocumentPreview();
  }

  setSection(section: Section): void {
    this.section = section;
    this.clearMessages();
    if (section === 'overview') this.loadOverviewSummary();
    if (section === 'members') this.loadMembers();
    if (section === 'reports') this.loadReport();
    if (section === 'statements') this.loadStatements();
    if (section === 'animals' || section === 'sold-animals' || section === 'previous-animals' || section === 'veterinary' || section === 'breeding') this.loadFarmData();
    if (section === 'feed') this.loadFeed();
    if (section === 'finance') this.loadFinance();
  }

  loadOverviewSummary(): void {
    this.loadMembers();
    this.loadStatements();
    this.api.animalSummary().subscribe({ next: x => this.animalSummary = x, error: err => this.showError(err) });
  }

  loadMembers(): void {
    this.api.getMembers().subscribe({
      next: data => {
        this.members = data;
        if (!this.uploadForm.memberId && data.length) this.uploadForm.memberId = data[0].memberId;
      },
      error: err => this.showError(err)
    });
  }

  loadStatements(): void {
    this.api.searchStatements().subscribe({
      next: data => this.statements = data,
      error: err => this.showError(err)
    });
  }

  createMember(): void {
    this.clearMessages();
    const accountNumber = this.memberForm.accountNumber.trim();
    const memberName = this.memberForm.memberName.trim();
    if (!accountNumber || !memberName) {
      this.errorMessage = 'खाते क्रमांक आणि सभासदाचे नाव आवश्यक आहे.';
      return;
    }
    const payload = { accountNumber, memberName, billType: this.memberForm.billType || 'गाय' };
    if (this.editingMemberId) {
      this.busy = true;
      this.api.updateMember(this.editingMemberId, payload).subscribe({
        next: updated => {
          this.members = this.members.map(m => m.memberId === updated.memberId ? updated : m);
          this.cancelMemberEdit();
          this.statusMessage = 'सभासदाची माहिती अद्यतनित झाली.';
          this.busy = false;
        },
        error: err => { this.showError(err); this.busy = false; }
      });
      return;
    }
    if (this.members.some(m => m.accountNumber === accountNumber)) {
      this.errorMessage = `खाते क्रमांक '${accountNumber}' आधीच नोंदवलेला आहे. कृपया दुसरा खाते क्रमांक वापरा किंवा यादीतील सभासद संपादित करा.`;
      return;
    }
    this.busy = true;
    this.api.createMember(payload).subscribe({
      next: member => {
        this.members = [...this.members, member];
        this.uploadForm.memberId = member.memberId;
        this.memberForm = { accountNumber: '', memberName: '', billType: 'गाय' };
        this.statusMessage = 'सभासद यशस्वीरित्या जतन झाला.';
        this.busy = false;
      },
      error: err => { this.showError(err); this.busy = false; }
    });
  }

  editMember(member: DairyMember): void {
    this.clearMessages();
    this.editingMemberId = member.memberId;
    this.memberForm = {
      accountNumber: member.accountNumber,
      memberName: member.memberName,
      billType: member.billType || 'गाय'
    };
  }

  cancelMemberEdit(): void {
    this.editingMemberId = null;
    this.memberForm = { accountNumber: '', memberName: '', billType: 'गाय' };
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.selectedFile = input.files?.[0] ?? null;
  }

  uploadStatement(): void {
    this.clearMessages();
    if (!this.uploadForm.memberId || !this.selectedFile) {
      this.errorMessage = 'Select a member and statement photo/PDF first.';
      return;
    }
    this.busy = true;
    this.api.uploadStatement(
      this.uploadForm.memberId, this.uploadForm.startDate,
      this.uploadForm.endDate, this.selectedFile
    ).subscribe({
      next: result => {
        this.selectedFile = null;
        this.busy = false;
        this.loadStatements();
        if (result.existing) {
          this.openStatement(
            result.statementId,
            `Statement #${result.statementId} मध्ये नवीन कागदपत्र जोडले. आकडे वाचून रकाने भरत आहे...`,
            true
          );
          return;
        }
        this.statementId = result.statementId;
        this.calculation = null;
        this.ocrText = '';
        this.ocrWarnings = [];
        this.autoFilledNotice = '';
        this.entries = this.makeEntries(this.uploadForm.startDate, this.uploadForm.endDate);
        this.reviewForm = { printedGrossAmount: null, printedTotalDeduction: null, printedNetAmount: null, verifiedBy: 'admin' };
        this.loadDocumentPreview(result.statementId);
        this.statusMessage = `Statement #${result.statementId} अपलोड झाले. फोटोवरून आकडे वाचून रकाने आपोआप भरत आहे...`;
        this.runAutoOcr(result.statementId);
      },
      error: err => { this.showError(err); this.busy = false; }
    });
  }

  tryOcr(): void {
    if (!this.statementId) return;
    this.clearMessages();
    this.runAutoOcr(this.statementId);
  }

  private runAutoOcr(id: number): void {
    this.ocrBusy = true;
    this.ocrWarnings = [];
    this.autoFilledNotice = '';
    this.api.processOcr(id).subscribe({
      next: r => {
        this.ocrBusy = false;
        try { this.ocrText = JSON.parse(r.rawJson || '{}').extractedText || ''; } catch { this.ocrText = r.rawJson || ''; }
        if (r.parsed) {
          this.applyParsedOcr(r.parsed);
        }
        this.statusMessage = r.message || 'फोटोवरून आकडे वाचले. कृपया जतन करण्यापूर्वी तपासा व आवश्यक असल्यास बदला.';
        this.loadStatements();
      },
      error: err => {
        this.ocrBusy = false;
        this.showError(err);
      }
    });
  }

  private applyParsedOcr(parsed: ParsedMilkStatement): void {
    const byDate = new Map((parsed.entries ?? []).map(e => [e.collectionDate, e]));
    this.entries = this.entries.map((row, idx) => {
      const match = byDate.get(row.collectionDate) ?? parsed.entries?.[idx];
      if (!match) return row;
      return {
        collectionDate: row.collectionDate,
        morningLitres: match.morningLitres ?? row.morningLitres,
        morningFat: match.morningFat ?? row.morningFat,
        morningSnf: match.morningSnf ?? row.morningSnf,
        morningRate: match.morningRate ?? row.morningRate,
        morningAmount: match.morningAmount ?? row.morningAmount,
        eveningLitres: match.eveningLitres ?? row.eveningLitres,
        eveningFat: match.eveningFat ?? row.eveningFat,
        eveningSnf: match.eveningSnf ?? row.eveningSnf,
        eveningRate: match.eveningRate ?? row.eveningRate,
        eveningAmount: match.eveningAmount ?? row.eveningAmount
      };
    });

    if (parsed.printedGrossAmount !== null && parsed.printedGrossAmount !== undefined) {
      this.reviewForm.printedGrossAmount = parsed.printedGrossAmount;
    }
    if (parsed.printedTotalDeduction !== null && parsed.printedTotalDeduction !== undefined) {
      this.reviewForm.printedTotalDeduction = parsed.printedTotalDeduction;
    }
    if (parsed.printedNetAmount !== null && parsed.printedNetAmount !== undefined) {
      this.reviewForm.printedNetAmount = parsed.printedNetAmount;
    }

    this.ocrWarnings = parsed.warnings ?? [];
    if (parsed.filledCells > 0) {
      this.autoFilledNotice = `फोटोवरून ${parsed.filledCells}/${parsed.totalCells} आकडे आपोआप भरले आहेत. कृपया मूळ कागदाशी पडताळून आवश्यक ते बदल करा आणि नंतर 'तपासणी जतन करा & calculate' वर क्लिक करा.`;
    }
  }

  private loadDocumentPreview(id: number): void {
    this.clearDocumentPreview();
    this.api.getStatementDocument(id).subscribe({
      next: blob => {
        this.documentIsPdf = blob.type === 'application/pdf';
        this.rawObjectUrl = URL.createObjectURL(blob);
        this.documentPreviewUrl = this.sanitizer.bypassSecurityTrustResourceUrl(this.rawObjectUrl);
      },
      error: () => {
        this.clearDocumentPreview();
      }
    });
  }

  private clearDocumentPreview(): void {
    if (this.rawObjectUrl) {
      URL.revokeObjectURL(this.rawObjectUrl);
      this.rawObjectUrl = null;
    }
    this.documentPreviewUrl = null;
    this.documentIsPdf = false;
  }

  hasRowMismatch(e: MilkEntry, side: 'morning' | 'evening'): boolean {
    const l = side === 'morning' ? e.morningLitres : e.eveningLitres;
    const r = side === 'morning' ? e.morningRate : e.eveningRate;
    const a = side === 'morning' ? e.morningAmount : e.eveningAmount;
    if (l != null && r != null && a != null && l > 0 && r > 0) {
      return Math.abs(l * r - a) > 2;
    }
    return false;
  }

  needsAttention(e: MilkEntry, side: 'morning' | 'evening', field: keyof MilkEntry): boolean {
    if (this.hasRowMismatch(e, side)) return true;
    const hasAnySide = side === 'morning'
      ? (e.morningLitres != null || e.morningFat != null || e.morningSnf != null || e.morningRate != null || e.morningAmount != null)
      : (e.eveningLitres != null || e.eveningFat != null || e.eveningSnf != null || e.eveningRate != null || e.eveningAmount != null);
    return hasAnySide && e[field] == null;
  }

  makeEntries(start: string, end: string): MilkEntry[] {
    const from = new Date(`${start}T12:00:00`);
    const to = new Date(`${end}T12:00:00`);
    const rows: MilkEntry[] = [];
    for (const d = new Date(from); d <= to; d.setDate(d.getDate() + 1)) {
      const date = new Date(d);
      rows.push({
        collectionDate: `${date.getFullYear()}-${String(date.getMonth()+1).padStart(2,'0')}-${String(date.getDate()).padStart(2,'0')}`,
        morningLitres: null, morningFat: null, morningSnf: null, morningRate: null, morningAmount: null,
        eveningLitres: null, eveningFat: null, eveningSnf: null, eveningRate: null, eveningAmount: null
      });
    }
    return rows;
  }

  saveReview(): void {
    if (!this.statementId) return;
    this.clearMessages();
    this.busy = true;
    this.api.saveReview(
      this.statementId, this.entries,
      this.reviewForm.printedGrossAmount,
      this.reviewForm.printedTotalDeduction,
      this.reviewForm.printedNetAmount
    ).subscribe({
      next: result => {
        this.calculation = result;
        this.statusMessage = 'Review saved. Check the calculated totals and warnings before verifying.';
        this.busy = false;
      },
      error: err => { this.showError(err); this.busy = false; }
    });
  }

  verifyStatement(): void {
    if (!this.statementId) return;
    if (this.calculation?.warnings.length &&
        !window.confirm('There are calculation differences or warnings. Have you checked the original chairman paper and do you want to verify anyway?')) {
      return;
    }
    this.clearMessages();
    this.busy = true;
    this.api.verify(this.statementId, this.reviewForm.verifiedBy, true).subscribe({
      next: () => {
        this.statusMessage = 'Statement verified successfully.';
        this.busy = false;
        this.loadStatements();
        this.loadReport();
      },
      error: err => { this.showError(err); this.busy = false; }
    });
  }

  deleteStatement(s: MilkStatement): void {
    const promptText = s.status === 'Verified'
      ? `Statement #${s.statementId} (${s.startDate} → ${s.endDate}) हे निश्चित (Verified) केलेले आहे. ते कायमचे काढून टाकायचे का?`
      : `Statement #${s.statementId} (${s.startDate} → ${s.endDate}) काढून टाकायचे का?`;
    if (!window.confirm(promptText)) return;

    this.clearMessages();
    this.busy = true;
    this.api.deleteStatement(s.statementId).subscribe({
      next: r => {
        this.busy = false;
        this.statements = this.statements.filter(x => x.statementId !== s.statementId);
        if (this.statementId === s.statementId) {
          this.statementId = null;
          this.entries = [];
          this.calculation = null;
          this.ocrText = '';
          this.ocrWarnings = [];
          this.autoFilledNotice = '';
          this.clearDocumentPreview();
        }
        this.statusMessage = r.message || `Statement #${s.statementId} काढून टाकले.`;
      },
      error: err => { this.showError(err); this.busy = false; }
    });
  }

  openStatement(id: number, customMessage?: string, autoOcrIfEmpty = false): void {
    this.clearMessages();
    this.api.getStatement(id).subscribe({
      next: s => {
        this.statementId = s.statementId;
        this.uploadForm.memberId = s.memberId;
        this.uploadForm.startDate = s.startDate;
        this.uploadForm.endDate = s.endDate;
        const savedEntries = (s.entries ?? []).map((e: any) => ({
          collectionDate: e.collectionDate,
          morningLitres: e.morningLitres, morningFat: e.morningFat, morningSnf: e.morningSnf,
          morningRate: e.morningRate, morningAmount: e.morningAmount,
          eveningLitres: e.eveningLitres, eveningFat: e.eveningFat, eveningSnf: e.eveningSnf,
          eveningRate: e.eveningRate, eveningAmount: e.eveningAmount
        }));
        this.entries = savedEntries.length ? savedEntries : this.makeEntries(s.startDate, s.endDate);
        this.reviewForm.printedGrossAmount = s.printedGrossAmount ?? null;
        this.reviewForm.printedTotalDeduction = s.printedTotalDeduction ?? null;
        this.reviewForm.printedNetAmount = s.printedNetAmount ?? null;
        this.calculation = null;
        this.ocrWarnings = [];
        this.autoFilledNotice = '';
        this.loadDocumentPreview(id);

        let parsedFromDb: ParsedMilkStatement | null = null;
        if (s.ocrRawJson) {
          try {
            const raw = JSON.parse(s.ocrRawJson);
            this.ocrText = raw.extractedText || '';
            parsedFromDb = raw.parsed ?? null;
          } catch {
            this.ocrText = s.ocrRawJson;
          }
        } else {
          this.ocrText = '';
        }

        if (!savedEntries.length && parsedFromDb && !autoOcrIfEmpty) {
          this.applyParsedOcr(parsedFromDb);
        }

        this.section = 'statements';
        this.statusMessage = customMessage ?? `Loaded statement #${id}.`;

        if (autoOcrIfEmpty && !savedEntries.length) {
          this.runAutoOcr(id);
        }
      },
      error: err => this.showError(err)
    });
  }

  loadReport(): void {
    this.api.monthlyReport(this.reportMonth, this.reportYear, this.reportMemberId ?? undefined).subscribe({
      next: report => this.report = report,
      error: err => { this.report = null; this.showError(err); }
    });
  }

  get verifiedStatementCount(): number { return this.statements.filter(s => s.status === 'Verified').length; }

  money(value: number | null | undefined): string {
    return new Intl.NumberFormat('en-IN', { style: 'currency', currency: 'INR', maximumFractionDigits: 2 }).format(value ?? 0);
  }


  animalTypeLabel(type: string | null | undefined): string {
    switch ((type || '').toLowerCase()) {
      case 'cow': case 'गाय': return 'गाय';
      case 'buffalo': case 'म्हैस': return 'म्हैस';
      case 'calf': case 'वासरू': return 'वासरू';
      default: return type || '—';
    }
  }

  loadFarmData(): void {
    this.api.getAnimals().subscribe({next:x=>{this.animals=x; if(x.length){if(!this.vetForm.animalId)this.vetForm.animalId=x[0].animalId;if(!this.breedingForm.animalId)this.breedingForm.animalId=x[0].animalId;} const active = x.filter(a => a.status === 'Active'); if(active.length && (!this.soldForm.animalId || !active.some(a => a.animalId === this.soldForm.animalId))) this.soldForm.animalId = active[0].animalId; if(!active.length) this.soldMode = 'direct';},error:e=>this.showError(e)});
    this.api.animalSummary().subscribe({next:x=>this.animalSummary=x,error:e=>this.showError(e)});
    this.api.getVeterinaryRecords().subscribe({next:x=>this.veterinaryRecords=x,error:e=>this.showError(e)});
    this.api.getBreedingRecords().subscribe({next:x=>this.breedingRecords=x,error:e=>this.showError(e)});
  }
  get activeAnimalsForSale(): any[] {
    return this.animals.filter(a => a.status === 'Active');
  }
  get soldAnimals(): any[] {
    return this.animals.filter(a => a.status === 'Sold');
  }
  get totalSoldAnimalsAmount(): number {
    return this.soldAnimals.reduce((sum, a) => sum + Number(a.salePrice ?? 0), 0);
  }
  acquisitionTypeLabel(type: string | null | undefined): string {
    return type === 'Previous' ? 'पूर्वीची जनावरे' : 'नवीन खरेदी';
  }
  saveSoldAnimal(): void {
    this.clearMessages();
    const exitDate = this.soldForm.exitDate;
    const priceRaw = this.soldForm.salePrice;
    const salePrice = (priceRaw === '' || priceRaw === null || priceRaw === undefined) ? null : Number(priceRaw);
    if (!exitDate || salePrice === null || !Number.isFinite(salePrice) || salePrice < 0) {
      this.errorMessage = 'कृपया विक्री तारीख आणि विक्री किंमत (₹) भरा.';
      return;
    }
    const notes = this.soldForm.notes?.trim() || null;
    if (this.soldMode === 'existing') {
      const animalId = Number(this.soldForm.animalId);
      if (!animalId) {
        this.errorMessage = 'कृपया विक्रीसाठी सक्रिय जनावर निवडा.';
        return;
      }
      this.api.updateAnimalStatus(animalId, { status: 'Sold', exitDate, salePrice, notes }).subscribe({
        next: () => {
          this.statusMessage = 'जनावराची विक्री नोंदवली आहे.';
          this.soldForm = { ...this.soldForm, animalId: 0, salePrice: null, notes: '' };
          this.loadFarmData();
        },
        error: e => this.showError(e)
      });
      return;
    }
    const animalCode = (this.soldForm.animalCode ?? '').trim();
    const name = (this.soldForm.name ?? '').trim();
    if (!animalCode || !name) {
      this.errorMessage = 'Animal ID आणि नाव आवश्यक आहे.';
      return;
    }
    const payload = {
      animalCode,
      name,
      animalType: this.soldForm.animalType || 'Cow',
      acquisitionType: 'Previous',
      status: 'Sold',
      breed: this.soldForm.breed?.trim() || null,
      exitDate,
      salePrice,
      notes
    };
    this.api.addAnimal(payload).subscribe({
      next: () => {
        this.statusMessage = 'विकलेले जनावर नोंदवले गेले.';
        this.soldForm = { ...this.soldForm, animalCode: '', name: '', breed: '', salePrice: null, notes: '' };
        this.loadFarmData();
      },
      error: e => this.showError(e)
    });
  }
  get isPreviousAnimalsView(): boolean {
    return this.section === 'previous-animals';
  }
  get visibleAnimals(): any[] {
    return this.animals.filter(a =>
      this.isPreviousAnimalsView ? a.acquisitionType === 'Previous' : a.acquisitionType !== 'Previous'
    );
  }
  get visibleAnimalStats(): { active: number; sold: number; dead: number } {
    return {
      active: this.visibleAnimals.filter(a => a.status === 'Active').length,
      sold: this.visibleAnimals.filter(a => a.status === 'Sold').length,
      dead: this.visibleAnimals.filter(a => a.status === 'Dead').length
    };
  }
  addAnimal(): void {
    this.clearMessages();
    const isPrevious = this.isPreviousAnimalsView;
    const animalCode = (this.animalForm.animalCode ?? '').trim();
    const name = (this.animalForm.name ?? '').trim();
    if (!animalCode || !name) { this.errorMessage = 'Animal ID आणि नाव आवश्यक आहे.'; return; }
    const priceRaw = this.animalForm.purchasePrice;
    const purchasePrice = isPrevious
      ? null
      : (priceRaw === '' || priceRaw === null || priceRaw === undefined ? null : Number(priceRaw));
    if (!isPrevious && (!this.animalForm.purchaseDate || purchasePrice === null || !Number.isFinite(purchasePrice) || purchasePrice < 0)) {
      this.errorMessage = 'नवीन खरेदीसाठी खरेदी तारीख आणि खरेदी किंमत (₹) आवश्यक आहे.';
      return;
    }
    const payload = {
      ...this.animalForm,
      animalCode,
      name,
      animalType: this.animalForm.animalType || 'Cow',
      acquisitionType: isPrevious ? 'Previous' : 'NewPurchase',
      breed: this.animalForm.breed?.trim() || null,
      dateOfBirth: this.animalForm.dateOfBirth || null,
      purchaseDate: isPrevious ? null : (this.animalForm.purchaseDate || null),
      purchasePrice,
      notes: this.animalForm.notes?.trim() || null
    };
    this.api.addAnimal(payload).subscribe({
      next: () => {
        this.statusMessage = isPrevious ? 'पूर्वीचे जनावर जतन झाले.' : 'नवीन खरेदी केलेले जनावर जतन झाले.';
        this.animalForm = { animalCode:'', name:'', animalType:'Cow', breed:'', dateOfBirth:'', purchaseDate:'', purchasePrice:null, notes:'' };
        this.loadFarmData();
      },
      error: e => this.showError(e)
    });
  }
  addFeed(): void {
    this.clearMessages();
    if (!this.feedForm.expenseDate) { this.errorMessage = 'कृपया खर्चाची तारीख निवडा.'; return; }
    if (!(this.feedForm.feedName ?? '').trim()) { this.errorMessage = 'कृपया चाऱ्याचे नाव भरा.'; return; }
    const payload = {
      ...this.feedForm,
      feedName: this.feedForm.feedName.trim(),
      quantityKg: Number(this.feedForm.quantityKg ?? 0),
      pricePerKg: Number(this.feedForm.pricePerKg ?? 0),
      notes: this.feedForm.notes?.trim() || null
    };
    this.api.addFeedExpense(payload).subscribe({
      next: () => {
        this.statusMessage = 'पशुखाद्य खर्च जतन झाला.';
        this.feedForm = { ...this.feedForm, feedName: '', quantityKg: 0, pricePerKg: 0, notes: '' };
        this.loadFeed();
      },
      error: e => this.showError(e)
    });
  }
  loadFeed(): void { this.api.getFeedExpenses().subscribe({next:x=>this.feedExpenses=x,error:e=>this.showError(e)}); }
  addVet(): void {
    this.clearMessages();
    if (!this.vetForm.animalId) { this.errorMessage = 'कृपया आधी जनावर निवडा.'; return; }
    if (!this.vetForm.treatmentDate) { this.errorMessage = 'कृपया उपचाराची तारीख निवडा.'; return; }
    const payload = {
      ...this.vetForm,
      medicineCost: Number(this.vetForm.medicineCost ?? 0),
      doctorFee: Number(this.vetForm.doctorFee ?? 0),
      notes: this.vetForm.notes?.trim() || null
    };
    this.api.addVeterinaryRecord(payload).subscribe({
      next: () => {
        this.statusMessage = 'उपचाराची नोंद जतन झाली.';
        this.vetForm = { ...this.vetForm, doctorName: '', diagnosis: '', medicineDetails: '', medicineCost: 0, doctorFee: 0, notes: '' };
        this.loadFarmData();
      },
      error: e => this.showError(e)
    });
  }
  addBreeding(): void {
    this.clearMessages();
    if (!this.breedingForm.animalId) { this.errorMessage = 'कृपया आधी जनावर निवडा.'; return; }
    if (!this.breedingForm.aiDate) { this.errorMessage = 'कृपया कृत्रिम रेतन तारीख निवडा.'; return; }
    const payload = {
      ...this.breedingForm,
      pregnancyConfirmedDate: this.breedingForm.pregnancyConfirmedDate || null,
      expectedCalvingDate: this.breedingForm.expectedCalvingDate || null,
      actualCalvingDate: this.breedingForm.actualCalvingDate || null
    };
    this.api.addBreedingRecord(payload).subscribe({
      next: () => {
        this.statusMessage = 'प्रजनन नोंद जतन झाली.';
        this.breedingForm = { ...this.breedingForm, semenCompany:'', bullId:'', semenBatchNumber:'', isPregnant:null, pregnancyConfirmedDate:'', expectedCalvingDate:'', actualCalvingDate:'', calvingNotes:'' };
        this.loadFarmData();
      },
      error: e => this.showError(e)
    });
  }
  setFinanceMode(mode: '30days' | 'monthly'): void {
    this.financeMode = mode;
    this.loadFinance();
  }
  setLast30Days(): void {
    this.financeMode = '30days';
    this.financeDatesEdited = false;
    this.financeTo = AppComponent.todayIso();
    this.financeFrom = AppComponent.daysAgoIso(29);
    this.loadFinance();
  }
  get verifiedStatementsList(): MilkStatement[] {
    return this.statements.filter(s => s.status === 'Verified');
  }
  get totalMilk30Days(): number {
    return Number(this.milk10Day1 || 0) + Number(this.milk10Day2 || 0) + Number(this.milk10Day3 || 0);
  }
  get totalFeedAndVetExpense(): number {
    return Number(this.finance?.feedAndVetExpenses ?? 0);
  }
  get calculated30DayProfit(): number {
    return this.totalMilk30Days - this.totalFeedAndVetExpense;
  }
  get ledgerTotals(): { milkIncome: number; feedAndVet: number; otherAndPurchase: number; netMilkProfit: number; overallProfitOrLoss: number } {
    return this.monthlyLedgers.reduce((acc, m) => ({
      milkIncome: acc.milkIncome + Number(m.milkIncome ?? 0),
      feedAndVet: acc.feedAndVet + Number(m.feedExpense ?? 0) + Number(m.veterinaryExpense ?? 0),
      otherAndPurchase: acc.otherAndPurchase + Number(m.otherExpense ?? 0) + Number(m.animalPurchaseExpense ?? 0),
      netMilkProfit: acc.netMilkProfit + Number(m.netMilkProfit ?? 0),
      overallProfitOrLoss: acc.overallProfitOrLoss + Number(m.overallProfitOrLoss ?? 0)
    }), { milkIncome: 0, feedAndVet: 0, otherAndPurchase: 0, netMilkProfit: 0, overallProfitOrLoss: 0 });
  }
  formatMonthYear(month: number, year: number): string {
    const label = this.monthOptions.find(m => m.value === month)?.label.split(' - ')[1] ?? '';
    return `${String(month).padStart(2, '0')}/${year}${label ? ` (${label})` : ''}`;
  }
  applyStatementToSlot(slot: 1 | 2 | 3, stmt: MilkStatement): void {
    const amount = Number(stmt.printedNetAmount ?? stmt.printedGrossAmount ?? 0);
    if (slot === 1) this.milk10Day1 = amount;
    if (slot === 2) this.milk10Day2 = amount;
    if (slot === 3) this.milk10Day3 = amount;
  }
  private applyTenDaySlots(src: any, cycleLabel = ''): void {
    this.milk10Day1 = Number(src?.slot1Amount ?? 0);
    this.milk10Day2 = Number(src?.slot2Amount ?? 0);
    this.milk10Day3 = Number(src?.slot3Amount ?? 0);
    this.milk10Day1Label = src?.slot1Label ?? '';
    this.milk10Day2Label = src?.slot2Label ?? '';
    this.milk10Day3Label = src?.slot3Label ?? '';
    this.milkCycleLabel = cycleLabel;
  }
  private formatCycleLabel(cycle: any): string {
    return `${String(cycle.month).padStart(2, '0')}/${cycle.year} मधील ${cycle.statementCount} तपासलेली बिले (${cycle.fromDate} ते ${cycle.toDate}).`;
  }
  fillVerifiedInto30Days(): void {
    const cycle = this.finance?.latestMilkCycle;
    if (cycle) {
      this.applyTenDaySlots(cycle, this.formatCycleLabel(cycle));
      return;
    }
    const list = [...this.verifiedStatementsList].sort((a, b) => b.startDate.localeCompare(a.startDate));
    const latestMonth = list[0]?.startDate?.slice(0, 7);
    const monthList = latestMonth ? list.filter(s => s.startDate.startsWith(latestMonth)) : [];
    const slotData: Record<string, any> = {};
    ([[1, 10], [11, 20], [21, 31]] as const).forEach(([minDay, maxDay], idx) => {
      const items = monthList.filter(s => {
        const d = Number(s.startDate.slice(8, 10));
        return d >= minDay && d <= maxDay;
      });
      const n = idx + 1;
      slotData[`slot${n}Amount`] = items.reduce((sum, s) => sum + Number(s.printedNetAmount ?? s.printedGrossAmount ?? 0), 0);
      slotData[`slot${n}Label`] = items
        .map(s => `${s.startDate.slice(8, 10)}-${s.startDate.slice(5, 7)} ते ${s.endDate.slice(8, 10)}-${s.endDate.slice(5, 7)}`)
        .join(', ');
    });
    this.applyTenDaySlots(slotData);
  }
  loadFinance(): void {
    if (!this.statements.length) this.loadStatements();
    const req = this.financeMode === '30days'
      ? this.api.financeSummary(this.financeFrom, this.financeTo)
      : this.api.financeMonthly(this.reportMonth, this.reportYear);
    req.subscribe({
      next: x => {
        this.finance = x;
        const cycle = this.financeMode === '30days' && !this.financeDatesEdited && x.latestMilkCycle && x.milkStatementCount < x.latestMilkCycle.statementCount
          ? x.latestMilkCycle
          : null;
        this.applyTenDaySlots(cycle ?? x, cycle ? this.formatCycleLabel(cycle) : '');
        if (!this.ledgerPeriodEdited) {
          this.ledgerMonth = this.financeMode === 'monthly' ? this.reportMonth : (cycle?.month ?? (new Date().getMonth() + 1));
          this.ledgerYear = this.financeMode === 'monthly' ? this.reportYear : (cycle?.year ?? new Date().getFullYear());
        }
      },
      error: e => this.showError(e)
    });
    this.api.getOtherExpenses().subscribe({ next: x => this.otherExpenses = x, error: e => this.showError(e) });
    this.loadMonthlyLedgers();
  }
  loadMonthlyLedgers(): void {
    this.api.getMonthlyProfitLosses().subscribe({ next: x => this.monthlyLedgers = x, error: e => this.showError(e) });
  }
  saveCurrentMonthLedger(): void {
    this.clearMessages();
    const month = Number(this.ledgerMonth);
    const year = Number(this.ledgerYear);
    if (month < 1 || month > 12 || year < 2000 || year > 2100) {
      this.errorMessage = 'कृपया वैध महिना आणि वर्ष निवडा.';
      return;
    }
    const payload = {
      year,
      month,
      milkIncome: this.totalMilk30Days,
      animalSaleIncome: Number(this.finance?.animalSaleIncome ?? 0),
      feedExpense: Number(this.finance?.feedExpense ?? 0),
      veterinaryExpense: Number(this.finance?.veterinaryExpense ?? 0),
      otherExpense: Number(this.finance?.otherExpense ?? 0),
      animalPurchaseExpense: Number(this.finance?.animalPurchaseExpense ?? 0),
      notes: this.ledgerNotes?.trim() || null
    };
    this.api.saveMonthlyProfitLoss(payload).subscribe({
      next: () => {
        this.statusMessage = `${this.formatMonthYear(month, year)} चा नफा / तोटा जतन झाला.`;
        this.ledgerNotes = '';
        this.loadMonthlyLedgers();
      },
      error: e => this.showError(e)
    });
  }
  syncAllMonthsLedger(): void {
    this.clearMessages();
    this.api.syncMonthlyProfitLosses().subscribe({
      next: list => {
        this.monthlyLedgers = list;
        this.statusMessage = `${list.length} महिन्यांचा नफा / तोटा DB नोंदींनुसार जतन केला.`;
      },
      error: e => this.showError(e)
    });
  }
  private escapeHtml(value: unknown): string {
    return String(value ?? '').replace(/[&<>"']/g, ch => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[ch]!));
  }
  private buildMonthlyLedgerPrintHtml(): string {
    const memberLabel = this.members[0]?.memberName
      ? `${this.members[0].accountNumber} — ${this.members[0].memberName}`
      : this.loggedInUser;
    const printedAt = new Date().toLocaleString('en-IN');
    const totals = this.ledgerTotals;
    const sumCol = (k: string) => this.monthlyLedgers.reduce((s, m) => s + Number(m[k] ?? 0), 0);
    const [totalFeed, totalVet, totalOther, totalPurchase, totalAnimalSale] = [
      sumCol('feedExpense'), sumCol('veterinaryExpense'), sumCol('otherExpense'),
      sumCol('animalPurchaseExpense'), sumCol('animalSaleIncome')
    ];

    const rows = this.monthlyLedgers.map(m => {
      const netCls = Number(m.netMilkProfit ?? 0) >= 0 ? 'pos' : 'neg';
      const ovCls = Number(m.overallProfitOrLoss ?? 0) >= 0 ? 'pos' : 'neg';
      return `<tr>
        <td><strong>${this.escapeHtml(this.formatMonthYear(m.month, m.year))}</strong>${m.notes ? `<div class="note">${this.escapeHtml(m.notes)}</div>` : ''}</td>
        <td class="num">${this.escapeHtml(this.money(m.milkIncome))}</td>
        <td class="num">${this.escapeHtml(this.money(m.animalSaleIncome))}</td>
        <td class="num">${this.escapeHtml(this.money(m.feedExpense))}</td>
        <td class="num">${this.escapeHtml(this.money(m.veterinaryExpense))}</td>
        <td class="num">${this.escapeHtml(this.money(m.otherExpense))}</td>
        <td class="num">${this.escapeHtml(this.money(m.animalPurchaseExpense))}</td>
        <td class="num ${netCls}">${this.escapeHtml(this.money(m.netMilkProfit))}</td>
        <td class="num ${ovCls}">${this.escapeHtml(this.money(m.overallProfitOrLoss))}</td>
      </tr>`;
    }).join('');

    return `<!doctype html>
<html lang="mr"><head><meta charset="utf-8"><title>मासिक नफा / तोटा अहवाल</title>
<style>
  @page { size: A4 landscape; margin: 12mm; }
  body { font-family: 'Segoe UI', Arial, sans-serif; color: #1a2922; margin: 0; font-size: 12px; }
  .head { display: flex; justify-content: space-between; align-items: flex-end; border-bottom: 2px solid #1d4e3b; padding-bottom: 10px; margin-bottom: 14px; }
  .head h1 { margin: 0 0 4px; font-size: 20px; color: #143a2b; }
  .meta { color: #55685f; font-size: 11px; }
  .kpis { display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; margin-bottom: 14px; }
  .kpi { border: 1px solid #cfe0d5; border-radius: 8px; padding: 8px 10px; background: #f6fbf7; }
  .kpi span { display: block; font-size: 10px; color: #586c62; margin-bottom: 3px; }
  .kpi strong { font-size: 14px; color: #143a2b; }
  table { width: 100%; border-collapse: collapse; font-size: 11.5px; }
  th, td { border: 1px solid #cfdcd4; padding: 7px 8px; text-align: left; }
  th { background: #edf5ef; color: #1c4432; font-weight: 700; }
  th.num, td.num { text-align: right; font-variant-numeric: tabular-nums; }
  .note { font-size: 10px; color: #677870; margin-top: 2px; }
  .pos { color: #166534; font-weight: 700; }
  .neg { color: #9c2c26; font-weight: 700; }
  tfoot td { background: #e9f3ec; font-weight: 700; border-top: 2px solid #1d4e3b; }
  .foot { margin-top: 18px; display: flex; justify-content: space-between; font-size: 11px; color: #586c62; }
</style></head><body>
  <div class="head">
    <div>
      <h1>Dairy Farm Management — सर्व महिन्यांचा नफा / तोटा अहवाल</h1>
      <div class="meta">सभासद / खाते: <strong>${this.escapeHtml(memberLabel)}</strong></div>
    </div>
    <div class="meta">प्रिंट दिनांक: ${this.escapeHtml(printedAt)}</div>
  </div>
  <div class="kpis">
    <div class="kpi"><span>नोंदवलेले महिने</span><strong>${this.monthlyLedgers.length} महिने</strong></div>
    <div class="kpi"><span>एकूण दूध विक्री उत्पन्न</span><strong>${this.escapeHtml(this.money(totals.milkIncome))}</strong></div>
    <div class="kpi"><span>एकूण चारा + पशुवैद्यकीय खर्च</span><strong>${this.escapeHtml(this.money(totals.feedAndVet))}</strong></div>
    <div class="kpi"><span>एकूण सर्वसमावेशक नफा / (तोटा)</span><strong class="${totals.overallProfitOrLoss >= 0 ? 'pos' : 'neg'}">${this.escapeHtml(this.money(totals.overallProfitOrLoss))}</strong></div>
  </div>
  <table>
    <thead>
      <tr>
        <th>महिना</th>
        <th class="num">दूध विक्री</th>
        <th class="num">जनावर विक्री</th>
        <th class="num">चारा खर्च</th>
        <th class="num">पशुवैद्यकीय खर्च</th>
        <th class="num">इतर खर्च</th>
        <th class="num">जनावर खरेदी</th>
        <th class="num">निव्वळ दूध नफा</th>
        <th class="num">एकूण नफा / (तोटा)</th>
      </tr>
    </thead>
    <tbody>${rows}</tbody>
    <tfoot>
      <tr>
        <td>एकूण (${this.monthlyLedgers.length} महिने)</td>
        <td class="num">${this.escapeHtml(this.money(totals.milkIncome))}</td>
        <td class="num">${this.escapeHtml(this.money(totalAnimalSale))}</td>
        <td class="num">${this.escapeHtml(this.money(totalFeed))}</td>
        <td class="num">${this.escapeHtml(this.money(totalVet))}</td>
        <td class="num">${this.escapeHtml(this.money(totalOther))}</td>
        <td class="num">${this.escapeHtml(this.money(totalPurchase))}</td>
        <td class="num ${totals.netMilkProfit >= 0 ? 'pos' : 'neg'}">${this.escapeHtml(this.money(totals.netMilkProfit))}</td>
        <td class="num ${totals.overallProfitOrLoss >= 0 ? 'pos' : 'neg'}">${this.escapeHtml(this.money(totals.overallProfitOrLoss))}</td>
      </tr>
    </tfoot>
  </table>
  <div class="foot">
    <span>Dairy Farm Management System</span>
    <span>स्वाक्षरी: _______________________</span>
  </div>
</body></html>`;
  }
  printMonthlyLedgers(): void {
    this.clearMessages();
    if (!this.monthlyLedgers.length) {
      this.errorMessage = 'प्रिंट करण्यासाठी किमान एक मासिक नफा / तोटा नोंद आवश्यक आहे.';
      return;
    }
    const frame = document.createElement('iframe');
    frame.style.position = 'fixed';
    frame.style.right = '0';
    frame.style.bottom = '0';
    frame.style.width = '0';
    frame.style.height = '0';
    frame.style.border = '0';
    document.body.appendChild(frame);

    const doc = frame.contentDocument || frame.contentWindow?.document;
    if (!doc) {
      frame.remove();
      window.print();
      return;
    }
    doc.open();
    doc.write(this.buildMonthlyLedgerPrintHtml());
    doc.close();

    const win = frame.contentWindow;
    const cleanup = () => { if (frame.parentNode) frame.remove(); };
    win?.addEventListener('afterprint', cleanup, { once: true });
    setTimeout(() => {
      win?.focus();
      win?.print();
      setTimeout(cleanup, 120000);
    }, 150);
  }
  openLedgerMonth(row: any): void {
    this.reportMonth = row.month;
    this.reportYear = row.year;
    this.ledgerMonth = row.month;
    this.ledgerYear = row.year;
    this.ledgerPeriodEdited = true;
    this.setFinanceMode('monthly');
  }
  deleteMonthLedger(id: number, row: any): void {
    if (!window.confirm(`${this.formatMonthYear(row.month, row.year)} ची नफा / तोटा नोंद काढायची का?`)) return;
    this.clearMessages();
    this.api.deleteMonthlyProfitLoss(id).subscribe({
      next: () => {
        this.statusMessage = `${this.formatMonthYear(row.month, row.year)} ची नोंद काढली आहे.`;
        this.loadMonthlyLedgers();
      },
      error: e => this.showError(e)
    });
  }
  addOtherExpense(): void {
    this.clearMessages();
    if (!this.otherForm.expenseDate) { this.errorMessage = 'कृपया खर्चाची तारीख निवडा.'; return; }
    if (!(this.otherForm.category ?? '').trim()) { this.errorMessage = 'कृपया खर्चाचा प्रकार भरा.'; return; }
    const payload = {
      ...this.otherForm,
      category: this.otherForm.category.trim(),
      description: (this.otherForm.description ?? '').trim(),
      amount: Number(this.otherForm.amount ?? 0),
      notes: this.otherForm.notes?.trim() || null
    };
    this.api.addOtherExpense(payload).subscribe({
      next: () => {
        this.statusMessage = 'इतर खर्च जतन झाला.';
        this.otherForm = { ...this.otherForm, description: '', amount: 0, notes: '' };
        this.loadFinance();
      },
      error: e => this.showError(e)
    });
  }
  setAnimalStatus(animal: any, status: string): void {
    const exitDate = status === 'Active' ? null : new Date().toISOString().slice(0,10);
    const entered = status === 'Sold' ? window.prompt('Enter sale price (₹):', '0') : null;
    if (status === 'Sold' && entered === null) return;
    const salePrice = status === 'Sold' ? Number(entered) : null;
    if (status === 'Sold' && (salePrice === null || !Number.isFinite(salePrice) || salePrice < 0)) { this.errorMessage='कृपया विक्रीची योग्य किंमत भरा.'; return; }
    this.api.updateAnimalStatus(animal.animalId,{status,exitDate,salePrice}).subscribe({next:()=>{this.statusMessage=`जनावराची स्थिती बदलली: ${status.toLowerCase()}.`;this.loadFarmData();},error:e=>this.showError(e)});
  }

  private clearMessages(): void { this.statusMessage = ''; this.errorMessage = ''; }
  private showError(err: HttpErrorResponse): void {
    if (err.status === 401) {
      localStorage.removeItem('dairy_token');
      localStorage.removeItem('dairy_user');
      this.token = '';
      this.authView = 'login';
      this.otpSent = false;
      this.otpInfoMessage = '';
      this.clearMessages();
      this.loginError = 'सत्र कालबाह्य झाले आहे किंवा लॉगिन आवश्यक आहे. कृपया पुन्हा लॉगिन करा.';
      this.loadCaptcha();
      return;
    }
    const validationErrors = err.error?.errors
      ? Object.values(err.error.errors).flat().join(' ')
      : null;
    const detail = err.error?.message ?? validationErrors ?? err.error?.title ?? err.error ?? err.message;
    this.errorMessage = typeof detail === 'string' ? detail : 'The API request failed. Check that the backend is running and the API URL is correct.';
  }
}

(() => {
    const form = document.getElementById('contract-form');
    const start = document.getElementById('StartDate');
    const end = document.getElementById('EndDate');
    const position = document.getElementById('EmployeePosition');
    const staffSelect = document.getElementById('StaffUserId');
    const replacesContractInput = document.getElementById('ReplacesContractId');
    const staffSelectLabel = document.getElementById('staff-select-label');
    const staffHelpText = document.getElementById('staff-help-text');
    const noStaffWarning = document.getElementById('no-staff-warning');
    const button = document.getElementById('save-contract');
    const radioNew = document.getElementById('radio-mode-new');
    const radioRenewal = document.getElementById('radio-mode-renewal');
    const labelNew = document.getElementById('label-mode-new');
    const labelRenewal = document.getElementById('label-mode-renewal');
    const iconBoxNew = document.getElementById('icon-box-new');
    const iconBoxRenewal = document.getElementById('icon-box-renewal');
    const indicatorNew = document.getElementById('indicator-new');
    const indicatorRenewal = document.getElementById('indicator-renewal');

    const hourlyRateInput = document.getElementById('HourlyRate');
    const maxDailyHoursInput = document.getElementById('MaxDailyWorkingHours');
    const maxWeeklyHoursInput = document.getElementById('MaxWeeklyWorkingHours');
    const contractTermsInput = document.getElementById('ContractTerms');
    const wageSourceBadge = document.getElementById('wage-source-badge');
    const hourlyRateGuidanceNote = document.getElementById('hourly-rate-guidance-note');
    const dailyHoursSourceBadge = document.getElementById('daily-hours-source-badge');
    const weeklyHoursSourceBadge = document.getElementById('weekly-hours-source-badge');
    const maxDailyGuidanceNote = document.getElementById('max-daily-guidance-note');
    const maxWeeklyGuidanceNote = document.getElementById('max-weekly-guidance-note');
    const applicableRuleNameEl = document.getElementById('applicable-rule-name');
    const applicableRuleEffectiveEl = document.getElementById('applicable-rule-effective');
    const applicableRuleDailyEl = document.getElementById('applicable-rule-daily');
    const applicableRuleWeeklyEl = document.getElementById('applicable-rule-weekly');
    const workingRuleStatusBadge = document.getElementById('working-rule-status-badge');
    const applicableRuleErrorEl = document.getElementById('applicable-working-time-rule-error');
    const regionalWageInput = document.getElementById('regional-minimum-wage-data');

    // Smart Guidance Elements
    const renewalGuidanceCard = document.getElementById('renewal-guidance-card');
    const guidanceIconBox = document.getElementById('guidance-icon-box');
    const guidanceIcon = document.getElementById('guidance-icon');
    const guidanceStatusBadge = document.getElementById('guidance-status-badge');
    const btnApplySuggestedDate = document.getElementById('btn-apply-suggested-date');
    const btnApplySuggestedDateText = document.getElementById('btn-apply-suggested-date-text');
    const snapshotContractNumber = document.getElementById('snapshot-contract-number');
    const snapshotPosition = document.getElementById('snapshot-position');
    const snapshotHourlyRate = document.getElementById('snapshot-hourly-rate');
    const snapshotTerm = document.getElementById('snapshot-term');
    const guidanceMessageBox = document.getElementById('guidance-message-box');
    const guidanceMessageText = document.getElementById('guidance-message-text');
    const startDateTip = document.getElementById('start-date-tip');
    const startDateGuidanceNote = document.getElementById('start-date-guidance-note');

    const cache = {};

    let regionalWage = 0;
    if (regionalWageInput && regionalWageInput.value) {
        regionalWage = parseFloat(regionalWageInput.value) || 0;
    }

    let isUserCustomRate = false;

    async function ensureRegionalWage() {
        if (regionalWage > 0) return regionalWage;
        try {
            const resp = await fetch('/ManagerContracts/BranchMinimumWage');
            if (resp.ok) {
                const data = await resp.json();
                if (data && data.minimumWage) {
                    regionalWage = parseFloat(data.minimumWage) || 0;
                    if (regionalWageInput) regionalWageInput.value = regionalWage;
                    const isRenewal = Boolean(radioRenewal?.checked);
                    if (!isRenewal && (!hourlyRateInput.value || !isUserCustomRate)) {
                        applyNewContractWage();
                    }
                }
            }
        } catch {
            // ignore network errors
        }
        return regionalWage;
    }

    const activeCardClasses = ['border-indigo-600', 'bg-gradient-to-br', 'from-indigo-50/70', 'via-white', 'to-indigo-50/20', 'shadow-md', 'shadow-indigo-100/50', 'ring-4', 'ring-indigo-600/10'];
    const inactiveCardClasses = ['border-slate-200', 'bg-white'];

    const activeIconClasses = ['bg-indigo-600', 'text-white', 'shadow-sm', 'shadow-indigo-300', 'scale-105'];
    const inactiveIconClasses = ['bg-slate-100', 'text-slate-500'];

    const activeIndicatorClasses = ['border-indigo-600', 'bg-indigo-600', 'text-white', 'shadow-sm'];
    const inactiveIndicatorClasses = ['border-slate-300', 'bg-white', 'text-transparent'];

    // Local today string in YYYY-MM-DD
    function getTodayString() {
        const now = new Date();
        const year = now.getFullYear();
        const month = String(now.getMonth() + 1).padStart(2, '0');
        const day = String(now.getDate()).padStart(2, '0');
        return `${year}-${month}-${day}`;
    }

    const todayStr = getTodayString();
    if (start) {
        start.min = todayStr;
    }

    function addDays(dateStr, days) {
        if (!dateStr) return '';
        const [y, m, d] = dateStr.split('-').map(Number);
        const dt = new Date(Date.UTC(y, m - 1, d));
        dt.setUTCDate(dt.getUTCDate() + days);
        return dt.toISOString().slice(0, 10);
    }

    function applyClasses(el, toAdd, toRemove) {
        if (!el) return;
        toRemove.forEach(c => el.classList.remove(c));
        toAdd.forEach(c => el.classList.add(c));
    }

    function updateModeStyles() {
        const isRenewal = Boolean(radioRenewal?.checked);

        if (isRenewal) {
            applyClasses(labelRenewal, activeCardClasses, inactiveCardClasses);
            applyClasses(labelNew, inactiveCardClasses, activeCardClasses);

            applyClasses(iconBoxRenewal, activeIconClasses, inactiveIconClasses);
            applyClasses(iconBoxNew, inactiveIconClasses, activeIconClasses);

            applyClasses(indicatorRenewal, activeIndicatorClasses, inactiveIndicatorClasses);
            applyClasses(indicatorNew, inactiveIndicatorClasses, activeIndicatorClasses);
        } else {
            applyClasses(labelNew, activeCardClasses, inactiveCardClasses);
            applyClasses(labelRenewal, inactiveCardClasses, activeCardClasses);

            applyClasses(iconBoxNew, activeIconClasses, inactiveIconClasses);
            applyClasses(iconBoxRenewal, inactiveIconClasses, activeIconClasses);

            applyClasses(indicatorNew, activeIndicatorClasses, inactiveIndicatorClasses);
            applyClasses(indicatorRenewal, inactiveIndicatorClasses, activeIndicatorClasses);
        }

        if (staffSelectLabel) {
            staffSelectLabel.textContent = isRenewal ? 'Staff for Renewal / Replacement' : 'New Staff';
        }
        if (staffHelpText) {
            staffHelpText.textContent = isRenewal
                ? 'Only displaying staff belonging to your branch who previously had an employment contract.'
                : 'Only displaying staff without an active contract (including new staff or staff whose previous contract was cancelled/expired). Branch and minimum wage will follow your managed branch.';
        }
        if (button) {
            button.textContent = isRenewal ? 'Save Renewal Draft' : 'Save Draft';
        }

        if (!isRenewal) {
            if (renewalGuidanceCard) {
                renewalGuidanceCard.classList.add('hidden');
            }
        }
    }

    function applyNewContractWage() {
        if (!hourlyRateInput) return;
        if (!isUserCustomRate || !hourlyRateInput.value) {
            if (regionalWage > 0) {
                hourlyRateInput.value = regionalWage;
            }
        }
        updateWageDisplayAndValidation();
    }

    function applyRenewalContractWage(opt) {
        if (!hourlyRateInput) return;
        if (opt && opt.dataset.hourlyRateRaw) {
            if (!isUserCustomRate || !hourlyRateInput.value) {
                hourlyRateInput.value = opt.dataset.hourlyRateRaw;
            }
        } else if (!opt || !opt.value) {
            if (!isUserCustomRate) {
                hourlyRateInput.value = '';
            }
        } else {
            if (!isUserCustomRate || !hourlyRateInput.value) {
                if (regionalWage > 0) {
                    hourlyRateInput.value = regionalWage;
                }
            }
        }
        updateWageDisplayAndValidation();
    }

    function applyCustomRateValidation(rate) {
        if (wageSourceBadge) {
            wageSourceBadge.textContent = 'Custom rate';
            wageSourceBadge.className = 'text-[11px] text-slate-600 font-medium';
        }
        if (isNaN(rate) || rate <= 0) {
            const msg = regionalWage > 0
                ? `Hourly rate cannot be lower than the regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h).`
                : 'Please enter a valid positive hourly rate.';
            if (hourlyRateGuidanceNote) {
                hourlyRateGuidanceNote.textContent = `⚠️ ${msg}`;
                hourlyRateGuidanceNote.className = 'text-[11px] text-rose-600 font-medium mt-1';
            }
            hourlyRateInput.setCustomValidity(msg);
        } else if (regionalWage > 0 && rate < regionalWage) {
            const msg = `Hourly rate cannot be lower than the regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h).`;
            if (hourlyRateGuidanceNote) {
                hourlyRateGuidanceNote.textContent = `⚠️ Rate cannot be lower than regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h).`;
                hourlyRateGuidanceNote.className = 'text-[11px] text-rose-600 font-medium mt-1';
            }
            hourlyRateInput.setCustomValidity(msg);
        } else {
            if (hourlyRateGuidanceNote) {
                hourlyRateGuidanceNote.textContent = 'Manually adjusted rate (must be at or above regional minimum wage).';
                hourlyRateGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
            }
            hourlyRateInput.setCustomValidity('');
        }
    }

    function updateWageDisplayAndValidation() {
        if (!hourlyRateInput) return;
        const isRenewal = Boolean(radioRenewal?.checked);
        const rate = parseFloat(hourlyRateInput.value);
        const opt = staffSelect && staffSelect.selectedIndex >= 0 ? staffSelect.options[staffSelect.selectedIndex] : null;

        if (isRenewal) {
            const historyRate = opt && opt.dataset.hourlyRateRaw ? parseFloat(opt.dataset.hourlyRateRaw) : 0;
            if (!opt || !opt.value) {
                if (wageSourceBadge) {
                    wageSourceBadge.textContent = 'Salary history';
                    wageSourceBadge.className = 'text-[11px] text-slate-400';
                }
                if (hourlyRateGuidanceNote) {
                    hourlyRateGuidanceNote.textContent = 'Select a staff member to auto-load salary history.';
                    hourlyRateGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
                }
            } else if (historyRate > 0 && rate === historyRate && !isUserCustomRate) {
                if (wageSourceBadge) {
                    wageSourceBadge.textContent = 'Salary history';
                    wageSourceBadge.className = 'text-[11px] text-emerald-600 font-medium';
                }
                if (hourlyRateGuidanceNote) {
                    hourlyRateGuidanceNote.textContent = `Auto-filled from staff salary history (${Number(historyRate).toLocaleString('vi-VN')} ₫/h, can be adjusted).`;
                    hourlyRateGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
                }
                hourlyRateInput.setCustomValidity('');
            } else if (regionalWage > 0 && rate === regionalWage && historyRate === 0 && !isUserCustomRate) {
                if (wageSourceBadge) {
                    wageSourceBadge.textContent = 'Regional min wage';
                    wageSourceBadge.className = 'text-[11px] text-indigo-600 font-medium';
                }
                if (hourlyRateGuidanceNote) {
                    hourlyRateGuidanceNote.textContent = `Auto-filled with regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h, can be adjusted).`;
                    hourlyRateGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
                }
                hourlyRateInput.setCustomValidity('');
            } else {
                applyCustomRateValidation(rate);
            }
        } else {
            if (regionalWage > 0 && rate === regionalWage && !isUserCustomRate) {
                if (wageSourceBadge) {
                    wageSourceBadge.textContent = 'Regional min wage';
                    wageSourceBadge.className = 'text-[11px] text-indigo-600 font-medium';
                }
                if (hourlyRateGuidanceNote) {
                    hourlyRateGuidanceNote.textContent = `Auto-filled with regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h, can be adjusted).`;
                    hourlyRateGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
                }
                hourlyRateInput.setCustomValidity('');
            } else {
                applyCustomRateValidation(rate);
            }
        }
    }

    if (hourlyRateInput) {
        hourlyRateInput.addEventListener('input', () => {
            isUserCustomRate = true;
            updateWageDisplayAndValidation();
        });
    }

    let isUserCustomHours = false;
    let applicableRule = null;
    let ruleRequestSeq = 0;

    function formatHoursNumber(val) {
        if (val == null || isNaN(val)) return '';
        const rounded = Math.round(val * 100) / 100;
        return Number.isInteger(rounded) ? String(rounded) : String(rounded);
    }

    function isQuarterHourStep(val) {
        return !isNaN(val) && Math.abs(val * 4 - Math.round(val * 4)) < 1e-6;
    }

    function setRuleError(message) {
        if (!applicableRuleErrorEl) return;
        if (message) {
            applicableRuleErrorEl.textContent = message;
            applicableRuleErrorEl.classList.remove('hidden');
        } else {
            applicableRuleErrorEl.textContent = '';
            applicableRuleErrorEl.classList.add('hidden');
        }
    }

    function applyWorkingRuleDisplay(rule) {
        applicableRule = rule;
        if (rule) {
            setRuleError('');
            if (applicableRuleNameEl) applicableRuleNameEl.textContent = rule.ruleName || 'Working Time Rule';
            if (applicableRuleEffectiveEl) applicableRuleEffectiveEl.textContent = rule.effectiveFrom || '—';
            if (applicableRuleDailyEl) applicableRuleDailyEl.textContent = `${formatHoursNumber(rule.maxDailyHours)} hours`;
            if (applicableRuleWeeklyEl) applicableRuleWeeklyEl.textContent = `${formatHoursNumber(rule.maxWeeklyHours)} hours`;
            if (workingRuleStatusBadge) {
                workingRuleStatusBadge.textContent = rule.status || 'APPLICABLE';
                workingRuleStatusBadge.classList.remove('hidden');
            }
            if (maxDailyHoursInput) maxDailyHoursInput.max = String(rule.maxDailyHours);
            if (maxWeeklyHoursInput) maxWeeklyHoursInput.max = String(rule.maxWeeklyHours);
        } else {
            if (applicableRuleNameEl) applicableRuleNameEl.textContent = 'No applicable Working Time Rule found';
            if (applicableRuleEffectiveEl) applicableRuleEffectiveEl.textContent = '—';
            if (applicableRuleDailyEl) applicableRuleDailyEl.textContent = '—';
            if (applicableRuleWeeklyEl) applicableRuleWeeklyEl.textContent = '—';
            if (workingRuleStatusBadge) workingRuleStatusBadge.classList.add('hidden');
            if (maxDailyHoursInput) maxDailyHoursInput.max = '24';
            if (maxWeeklyHoursInput) maxWeeklyHoursInput.max = '168';
        }
        validateWorkingHours();
    }

    async function refreshApplicableWorkingRule() {
        if (!start) return;
        const seq = ++ruleRequestSeq;
        const startDate = start.value || '';
        const url = startDate
            ? `/ManagerContracts/ApplicableWorkingTimeRule?startDate=${encodeURIComponent(startDate)}`
            : '/ManagerContracts/ApplicableWorkingTimeRule';

        try {
            const resp = await fetch(url, { headers: { Accept: 'application/json' } });
            if (seq !== ruleRequestSeq) return;
            if (!resp.ok) {
                let errMsg = 'No applicable Working Time Rule found for the selected Start Date.';
                try {
                    const body = await resp.json();
                    if (body && body.message) errMsg = body.message;
                } catch { /* ignore */ }
                setRuleError(errMsg);
                applyWorkingRuleDisplay(null);
                return;
            }
            const data = await resp.json();
            if (seq !== ruleRequestSeq) return;
            applyWorkingRuleDisplay(data);
        } catch {
            if (seq !== ruleRequestSeq) return;
            setRuleError('Unable to load the applicable Working Time Rule for this Start Date.');
            applyWorkingRuleDisplay(null);
        }
    }

    function applyWorkingHoursForSelection(opt) {
        if (isUserCustomHours) {
            validateWorkingHours();
            return;
        }
        const isRenewal = Boolean(radioRenewal && radioRenewal.checked);
        if (isRenewal && opt && opt.dataset.contractId) {
            const d = opt.dataset.maxDailyHours || '';
            const w = opt.dataset.maxWeeklyHours || '';
            if (maxDailyHoursInput) {
                maxDailyHoursInput.value = d;
            }
            if (maxWeeklyHoursInput) {
                maxWeeklyHoursInput.value = w;
            }
            if (dailyHoursSourceBadge) {
                dailyHoursSourceBadge.textContent = d ? 'From previous contract' : '0.25h steps';
                dailyHoursSourceBadge.className = d ? 'text-[11px] text-emerald-600 font-medium' : 'text-[11px] text-slate-400 font-medium';
            }
            if (weeklyHoursSourceBadge) {
                weeklyHoursSourceBadge.textContent = w ? 'From previous contract' : '0.25h steps';
                weeklyHoursSourceBadge.className = w ? 'text-[11px] text-emerald-600 font-medium' : 'text-[11px] text-slate-400 font-medium';
            }
        } else {
            if (dailyHoursSourceBadge) {
                dailyHoursSourceBadge.textContent = '0.25h steps';
                dailyHoursSourceBadge.className = 'text-[11px] text-slate-400 font-medium';
            }
            if (weeklyHoursSourceBadge) {
                weeklyHoursSourceBadge.textContent = '0.25h steps';
                weeklyHoursSourceBadge.className = 'text-[11px] text-slate-400 font-medium';
            }
        }
        validateWorkingHours();
    }

    function validateWorkingHours() {
        if (!maxDailyHoursInput || !maxWeeklyHoursInput) return;

        const dailyRaw = maxDailyHoursInput.value.trim();
        const weeklyRaw = maxWeeklyHoursInput.value.trim();
        const dailyVal = dailyRaw ? Number(dailyRaw) : NaN;
        const weeklyVal = weeklyRaw ? Number(weeklyRaw) : NaN;

        let dailyMsg = '';
        if (!dailyRaw || isNaN(dailyVal) || dailyVal <= 0) {
            dailyMsg = 'Maximum Daily Working Hours is required and must be greater than 0.';
        } else if (!isQuarterHourStep(dailyVal)) {
            dailyMsg = 'Maximum Daily Working Hours must be a multiple of 0.25 hours (15 minutes).';
        } else if (dailyVal > 24) {
            dailyMsg = 'Maximum Daily Working Hours cannot exceed 24 hours.';
        } else if (applicableRule && applicableRule.maxDailyHours != null && dailyVal > Number(applicableRule.maxDailyHours)) {
            dailyMsg = `Maximum Daily Working Hours (${formatHoursNumber(dailyVal)}h) exceeds the applicable Working Time Rule limit (${formatHoursNumber(applicableRule.maxDailyHours)}h).`;
        } else if (!applicableRule) {
            dailyMsg = 'An applicable Working Time Rule must exist for the selected Start Date.';
        }

        maxDailyHoursInput.setCustomValidity(dailyMsg);
        if (maxDailyGuidanceNote) {
            if (dailyMsg) {
                maxDailyGuidanceNote.textContent = dailyMsg;
                maxDailyGuidanceNote.className = 'text-[11px] text-rose-600 font-medium mt-1';
            } else {
                const limitNote = applicableRule ? ` (Rule max: ${formatHoursNumber(applicableRule.maxDailyHours)}h/day).` : '.';
                maxDailyGuidanceNote.textContent = `Valid: 0.25h multiple${limitNote}`;
                maxDailyGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
            }
        }

        let weeklyMsg = '';
        if (!weeklyRaw || isNaN(weeklyVal) || weeklyVal <= 0) {
            weeklyMsg = 'Maximum Weekly Working Hours is required and must be greater than 0.';
        } else if (!isQuarterHourStep(weeklyVal)) {
            weeklyMsg = 'Maximum Weekly Working Hours must be a multiple of 0.25 hours (15 minutes).';
        } else if (weeklyVal > 168) {
            weeklyMsg = 'Maximum Weekly Working Hours cannot exceed 168 hours.';
        } else if (!isNaN(dailyVal) && weeklyVal < dailyVal) {
            weeklyMsg = 'Maximum Weekly Working Hours must be greater than or equal to Maximum Daily Working Hours.';
        } else if (applicableRule && applicableRule.maxWeeklyHours != null && weeklyVal > Number(applicableRule.maxWeeklyHours)) {
            weeklyMsg = `Maximum Weekly Working Hours (${formatHoursNumber(weeklyVal)}h) exceeds the applicable Working Time Rule limit (${formatHoursNumber(applicableRule.maxWeeklyHours)}h).`;
        } else if (!applicableRule) {
            weeklyMsg = 'An applicable Working Time Rule must exist for the selected Start Date.';
        }

        maxWeeklyHoursInput.setCustomValidity(weeklyMsg);
        if (maxWeeklyGuidanceNote) {
            if (weeklyMsg) {
                maxWeeklyGuidanceNote.textContent = weeklyMsg;
                maxWeeklyGuidanceNote.className = 'text-[11px] text-rose-600 font-medium mt-1';
            } else {
                const limitNote = applicableRule ? ` (Rule max: ${formatHoursNumber(applicableRule.maxWeeklyHours)}h/week).` : '.';
                maxWeeklyGuidanceNote.textContent = `Valid: >= daily limit, 0.25h multiple${limitNote}`;
                maxWeeklyGuidanceNote.className = 'text-[11px] text-slate-500 mt-1';
            }
        }
    }

    [maxDailyHoursInput, maxWeeklyHoursInput].filter(Boolean).forEach(el => {
        el.addEventListener('input', () => {
            isUserCustomHours = true;
            if (dailyHoursSourceBadge && el === maxDailyHoursInput) {
                dailyHoursSourceBadge.textContent = 'Manager input';
                dailyHoursSourceBadge.className = 'text-[11px] text-slate-600 font-medium';
            }
            if (weeklyHoursSourceBadge && el === maxWeeklyHoursInput) {
                weeklyHoursSourceBadge.textContent = 'Manager input';
                weeklyHoursSourceBadge.className = 'text-[11px] text-slate-600 font-medium';
            }
            validateWorkingHours();
        });
    });

    const btnFillTermsVi = document.getElementById('btn-fill-terms-vi');
    const btnFillTermsEn = document.getElementById('btn-fill-terms-en');

    const defaultTermsVi = `ĐIỀU KHOẢN VÀ ĐIỀU KIỆN LAO ĐỘNG
EMPLOYMENT CONTRACT TERMS

1. Thời gian và lịch làm việc (Working Schedule & Shifts)
Người lao động làm việc theo hình thức không trọn thời gian (Part-time), với lịch làm việc linh hoạt được tổ chức theo ca tại chi nhánh đã thỏa thuận.
Thời gian làm việc tối đa trong ngày và trong tuần được xác định theo thông tin ghi nhận trong hợp đồng, đồng thời phải tuân thủ quy định về thời giờ làm việc có hiệu lực và quy định pháp luật hiện hành.
Việc đăng ký ca, phân công ca và đổi ca trên WorkShift được kiểm soát theo giới hạn thời gian làm việc đã thỏa thuận trong hợp đồng và quy định thời gian làm việc đang áp dụng. Trường hợp hai giới hạn khác nhau, hệ thống áp dụng giới hạn thấp hơn để kiểm soát việc xếp ca.
Lịch làm việc được Người quản lý (Manager) công bố định kỳ hằng tuần. Người lao động có thể đăng ký ca làm việc, yêu cầu đổi ca hoặc được phân công ca theo nhu cầu hoạt động của cửa hàng và quy định của hệ thống.
WorkShift không hỗ trợ tổ chức làm thêm giờ vào ngày làm việc thông thường và không tổ chức ca làm việc ban đêm.
Việc bố trí làm việc vào ngày nghỉ lễ, Tết phải có sự đồng ý của người lao động và đáp ứng các điều kiện theo quy định pháp luật.
Người lao động có trách nhiệm theo dõi, tuân thủ lịch làm việc đã được xác nhận và thực hiện các yêu cầu nghỉ, đi muộn, về sớm hoặc đổi ca theo quy trình quản lý của cửa hàng, trừ trường hợp khẩn cấp hoặc trường hợp pháp luật quy định khác.

2. Chấm công và bảo vệ dữ liệu cá nhân (Attendance & Data Privacy)
Người lao động thực hiện chấm công khi bắt đầu ca làm việc (Check-in) và kết thúc ca làm việc (Check-out) thông qua ứng dụng WorkShift.
Hệ thống sử dụng công nghệ xác minh khuôn mặt và vị trí địa lý để hỗ trợ xác thực việc chấm công tại chi nhánh được phân công.
Việc thu thập, xử lý, lưu trữ và sử dụng dữ liệu cá nhân được thực hiện đúng mục đích, trong phạm vi cần thiết và phù hợp với quy định pháp luật về bảo vệ dữ liệu cá nhân.
Người lao động được thông báo về mục đích xử lý, loại dữ liệu được thu thập, phạm vi sử dụng, thời gian lưu trữ và các quyền liên quan đến dữ liệu cá nhân. Việc lấy sự đồng ý được thực hiện trong những trường hợp pháp luật yêu cầu.
Người sử dụng lao động và đơn vị vận hành hệ thống có trách nhiệm áp dụng các biện pháp kỹ thuật và tổ chức phù hợp để bảo vệ dữ liệu cá nhân, ngăn ngừa việc truy cập, sử dụng hoặc tiết lộ dữ liệu trái phép.
Người lao động không được thực hiện hành vi chấm công hộ, giả mạo khuôn mặt, giả mạo vị trí hoặc can thiệp trái phép vào dữ liệu chấm công.
Trường hợp phát sinh lỗi kỹ thuật hoặc sai lệch dữ liệu chấm công, người lao động có quyền yêu cầu kiểm tra, giải thích và điều chỉnh theo quy trình của hệ thống.

3. Tiền lương và thanh toán (Compensation & Payroll)
Người lao động được trả lương theo giờ với mức lương đã thỏa thuận, không thấp hơn mức lương tối thiểu theo giờ áp dụng tại khu vực làm việc theo quy định pháp luật hiện hành.
Tiền lương được xác định dựa trên thời gian làm việc hợp lệ, mức lương có hiệu lực tại thời điểm làm việc, thời gian được hưởng lương theo quy định pháp luật và các khoản bổ sung hợp pháp.
Tiền lương được tổng hợp và đối chiếu theo chu kỳ hằng tuần, từ thứ Hai đến Chủ nhật, căn cứ vào bảng chấm công đã được xác nhận.
Tiền lương làm việc vào ngày nghỉ lễ, Tết được tính theo mức quy định của pháp luật, tối thiểu bằng 300% mức lương giờ thực trả của công việc đang làm, chưa bao gồm tiền lương ngày nghỉ lễ, Tết mà người lao động được hưởng theo quy định pháp luật, nếu thuộc trường hợp áp dụng.
Thời gian không làm việc không được tính vào tiền lương, trừ thời gian nghỉ hưởng lương hoặc các trường hợp khác mà pháp luật quy định.
Người lao động có thể được hưởng các khoản thưởng theo kết quả làm việc, mức độ hoàn thành công việc và chính sách hợp pháp của cửa hàng. Không áp dụng hình thức phạt tiền hoặc cắt lương thay cho việc xử lý kỷ luật lao động.
Các khoản phụ cấp và khoản bổ sung khác, nếu có, được thực hiện theo thỏa thuận hợp pháp giữa người sử dụng lao động và người lao động.
Việc xem xét nâng lương được thực hiện căn cứ vào kết quả làm việc, thỏa thuận giữa hai bên, chính sách tiền lương của cửa hàng và các yêu cầu của pháp luật.
Khi mức lương tối thiểu vùng thay đổi, người sử dụng lao động có trách nhiệm rà soát và điều chỉnh mức lương, nội dung hợp đồng hoặc các thỏa thuận liên quan khi cần thiết để bảo đảm phù hợp với quy định pháp luật.
Việc thay đổi mức lương được thực hiện trên cơ sở thỏa thuận hợp pháp hoặc yêu cầu của pháp luật và được ghi nhận theo thời gian hiệu lực tương ứng.
Hình thức và thời hạn thanh toán tiền lương được hai bên thỏa thuận trong hợp đồng lao động chính thức, phù hợp với quy định pháp luật.
WorkShift hỗ trợ tổng hợp bảng công, tính lương, cung cấp phiếu lương và ghi nhận trạng thái thanh toán do người có thẩm quyền xác nhận. Hệ thống không trực tiếp thực hiện giao dịch thanh toán tiền lương.
Người lao động có quyền kiểm tra bảng công, phiếu lương và yêu cầu giải thích hoặc điều chỉnh khi phát hiện sai lệch.

4. Kỷ luật lao động và chấm dứt hợp đồng (Discipline & Contract Termination)
Người lao động có trách nhiệm tuân thủ nội quy lao động, quy trình làm việc, quy định an toàn và các nghĩa vụ đã thỏa thuận trong hợp đồng lao động.
Các hành vi vi phạm có thể được ghi nhận và thông báo trên WorkShift nhằm phục vụ việc quản lý, nhắc nhở và xem xét trách nhiệm của người lao động.
Số lần cảnh báo trên hệ thống chỉ được sử dụng làm thông tin hỗ trợ quản lý, không mặc nhiên là căn cứ pháp lý để xử lý kỷ luật hoặc chấm dứt hợp đồng lao động.
Việc xử lý kỷ luật, đơn phương chấm dứt hoặc chấm dứt hợp đồng lao động phải có căn cứ, trình tự, thủ tục và thời hạn báo trước phù hợp với quy định pháp luật.
Các thủ tục pháp lý liên quan đến xử lý kỷ luật và chấm dứt hợp đồng lao động do người sử dụng lao động thực hiện bên ngoài WorkShift.
WorkShift hỗ trợ ghi nhận lý do, thông tin và thời điểm chấm dứt hợp đồng để phục vụ quản lý lịch làm việc, chấm công, quyền truy cập các chức năng liên quan và tính lương.
Các quyền lợi, khoản tiền lương và nghĩa vụ còn tồn tại khi chấm dứt hợp đồng được giải quyết theo quy định pháp luật.
Dữ liệu lịch sử liên quan đến hợp đồng, chấm công và tiền lương được lưu trữ phù hợp với mục đích quản lý và quy định pháp luật về lưu trữ, bảo vệ dữ liệu cá nhân.

5. Giao kết và quản lý thông tin hợp đồng (Contract Execution & Management)
Hai bên có trách nhiệm thực hiện đầy đủ các nội dung đã thỏa thuận trong hợp đồng lao động chính thức.
WorkShift hỗ trợ khởi tạo, quản lý và xác nhận thông tin hợp đồng nhằm phục vụ các nghiệp vụ đăng ký ca, phân công ca, chấm công và tính lương.
Người lao động có trách nhiệm kiểm tra thông tin hợp đồng, bao gồm thời hạn hợp đồng, vị trí công việc, mức lương theo giờ, giới hạn thời gian làm việc và các điều khoản liên quan trước khi xác nhận trên hệ thống.
Trường hợp thông tin chưa phù hợp với nội dung đã thỏa thuận, người lao động có quyền gửi yêu cầu chỉnh sửa để Người quản lý xem xét trước khi phê duyệt hợp đồng.
Việc xác nhận thông tin của người lao động và phê duyệt của người quản lý trên WorkShift là các thao tác quản lý nghiệp vụ nội bộ, không mặc nhiên thay thế việc ký kết hợp đồng lao động theo quy định pháp luật.
WorkShift không cung cấp chức năng chữ ký số, chứng thư số hoặc giao kết hợp đồng lao động điện tử có giá trị pháp lý.
Hợp đồng lao động chính thức được giao kết giữa người sử dụng lao động và người lao động bên ngoài WorkShift bằng hình thức phù hợp với quy định pháp luật.
Người sử dụng lao động có trách nhiệm cung cấp và lưu trữ hợp đồng lao động chính thức cùng các hồ sơ pháp lý liên quan. WorkShift chỉ lưu trữ những thông tin cần thiết để phục vụ các nghiệp vụ thuộc phạm vi hệ thống.
Thời hạn hợp đồng do hai bên thỏa thuận. Đối với hợp đồng xác định thời hạn, thời hạn hợp đồng không vượt quá giới hạn do pháp luật quy định.
Việc ký tiếp, sửa đổi, bổ sung, thay thế hoặc chấm dứt hợp đồng được thực hiện theo thỏa thuận hợp pháp giữa hai bên và quy định pháp luật hiện hành.

6. Trách nhiệm vật chất và bồi thường thiệt hại (Material Liability & Compensation)
Người lao động có trách nhiệm sử dụng, bảo quản tài sản, trang thiết bị và công cụ làm việc được giao đúng mục đích, đồng thời tuân thủ các quy định về quản lý tài sản của cửa hàng.
Trường hợp người lao động gây thiệt hại tài sản, trách nhiệm bồi thường được xác định dựa trên lỗi, mức độ thiệt hại thực tế, hoàn cảnh và các căn cứ theo quy định pháp luật.
Việc xác định trách nhiệm vật chất, mức bồi thường và thực hiện các thủ tục liên quan do người sử dụng lao động thực hiện theo quy định pháp luật.
WorkShift hỗ trợ ghi nhận, phê duyệt nghiệp vụ và theo dõi các khoản bồi thường đã được xác định hợp pháp.
Khoản khấu trừ tiền lương để thực hiện nghĩa vụ bồi thường phải được thông báo rõ ràng cho người lao động, có căn cứ hợp pháp và không vượt quá giới hạn pháp luật cho phép.
Đối với chu kỳ tính lương hằng tuần, WorkShift áp dụng giới hạn khấu trừ bồi thường tối đa 30% tiền lương tuần đủ điều kiện khấu trừ như một quy tắc kiểm soát nội bộ.
Người sử dụng lao động có trách nhiệm xác định và kiểm soát tổng mức khấu trừ thực tế theo giới hạn tiền lương hằng tháng sau các khoản bảo hiểm bắt buộc và thuế thu nhập cá nhân theo quy định pháp luật.
Phần nghĩa vụ bồi thường chưa được thực hiện có thể được chuyển sang các kỳ lương tiếp theo trên cơ sở phù hợp với quy định pháp luật cho đến khi nghĩa vụ được hoàn thành.
Người lao động có quyền được biết lý do bồi thường, số tiền phải bồi thường, số tiền đã khấu trừ, số dư còn lại và yêu cầu giải thích hoặc xem xét khi phát hiện sai lệch.

7. Thời gian nghỉ ngơi và chế độ nghỉ (Rest Periods & Leave Entitlements)
Người lao động được bảo đảm thời gian nghỉ giữa giờ, nghỉ chuyển ca, nghỉ hằng tuần và các chế độ nghỉ khác theo điều kiện áp dụng và quy định pháp luật.
Việc bố trí lịch làm việc phải phù hợp với giới hạn thời gian làm việc đã thỏa thuận trong hợp đồng, quy định thời gian làm việc có hiệu lực và các quy định pháp luật về nghỉ ngơi.
Người lao động được nghỉ lễ, Tết và hưởng nguyên lương theo quy định pháp luật. Số ngày nghỉ lễ, Tết được xác định theo các quy định có hiệu lực tại từng thời điểm.
Đối với hình thức làm việc không trọn thời gian và lịch làm việc linh hoạt, thời gian nghỉ và tiền lương được hưởng trong các ngày nghỉ được xác định theo thỏa thuận hợp pháp giữa hai bên và quy định pháp luật áp dụng.
Người lao động có thể gửi yêu cầu nghỉ thông qua WorkShift để Người quản lý xem xét và xử lý theo quy trình của cửa hàng.
Các chế độ nghỉ phép năm hưởng lương, nghỉ việc riêng hưởng lương và những quyền lợi nghỉ hưởng lương khác chưa thuộc phạm vi chức năng của WorkShift được người sử dụng lao động quản lý, tính toán và giải quyết bên ngoài hệ thống.
Các quy định nội bộ về thời hạn, số lần gửi yêu cầu nghỉ hoặc phạm vi chức năng của WorkShift không làm mất hoặc hạn chế quyền nghỉ ngơi và quyền hưởng lương hợp pháp của người lao động.

8. An toàn lao động và trang bị bảo hộ (Occupational Safety & Protective Equipment)
Người sử dụng lao động có trách nhiệm bảo đảm điều kiện làm việc an toàn, vệ sinh, hướng dẫn các quy trình an toàn lao động và cung cấp trang thiết bị bảo hộ cần thiết phù hợp với tính chất công việc.
Người lao động có trách nhiệm tuân thủ các hướng dẫn an toàn, quy trình vận hành, quy định vệ sinh và sử dụng đúng mục đích các trang thiết bị được giao.
Người lao động có trách nhiệm thông báo kịp thời cho Người quản lý khi phát hiện nguy cơ mất an toàn, sự cố, hư hỏng trang thiết bị hoặc các tình huống có thể gây thiệt hại tại nơi làm việc.
Các quyền, nghĩa vụ và trách nhiệm liên quan đến an toàn, vệ sinh lao động được thực hiện theo quy định pháp luật hiện hành.
Việc cung cấp, quản lý trang bị bảo hộ và tổ chức thực hiện các biện pháp an toàn lao động thuộc trách nhiệm của người sử dụng lao động và được thực hiện bên ngoài WorkShift.

9. Đào tạo và phát triển kỹ năng (Training & Professional Development)
Người sử dụng lao động có trách nhiệm hướng dẫn người lao động về nội dung công việc, quy trình vận hành, tiêu chuẩn phục vụ khách hàng và các kỹ năng cần thiết phù hợp với vị trí làm việc.
Người lao động có trách nhiệm tham gia các hoạt động hướng dẫn, đào tạo cần thiết, nâng cao kỹ năng và thực hiện công việc theo yêu cầu đã thỏa thuận.
Việc tổ chức đào tạo, đánh giá kết quả đào tạo và phát triển kỹ năng được thực hiện theo chính sách của cửa hàng và thỏa thuận giữa hai bên.
Các nội dung liên quan đến đào tạo nghề, chi phí đào tạo và cam kết đào tạo, nếu có, được thực hiện theo thỏa thuận riêng và quy định pháp luật.
WorkShift không trực tiếp quản lý các chương trình đào tạo, chi phí đào tạo hoặc hồ sơ phát triển nghề nghiệp của người lao động.

10. Bảo hiểm và nghĩa vụ tài chính (Insurance & Financial Obligations)
Việc tham gia, đóng và hưởng các chế độ bảo hiểm xã hội, bảo hiểm y tế và bảo hiểm thất nghiệp của người lao động được thực hiện theo đối tượng, điều kiện và mức đóng do pháp luật quy định.
Người sử dụng lao động và người lao động có trách nhiệm thực hiện đầy đủ các nghĩa vụ bảo hiểm thuộc phạm vi trách nhiệm của mình.
Việc xác định, kê khai, khấu trừ và thực hiện nghĩa vụ thuế thu nhập cá nhân cùng các nghĩa vụ tài chính liên quan được thực hiện theo quy định pháp luật hiện hành.
WorkShift không trực tiếp thực hiện các nghiệp vụ đăng ký, kê khai, tính toán, đóng hoặc giải quyết chế độ bảo hiểm xã hội, bảo hiểm y tế và bảo hiểm thất nghiệp.
WorkShift không hỗ trợ tính thuế thu nhập cá nhân, giảm trừ gia cảnh, quyết toán thuế hoặc các nghĩa vụ tài chính và pháp lý nâng cao khác.
Các nghiệp vụ bảo hiểm, thuế và nghĩa vụ tài chính ngoài phạm vi hệ thống được người sử dụng lao động và người lao động thực hiện bên ngoài WorkShift theo quy định pháp luật.
Việc không hỗ trợ các nghiệp vụ này trên WorkShift không làm thay đổi, hạn chế hoặc miễn trừ các quyền lợi và nghĩa vụ hợp pháp của các bên.`;

    const defaultTermsEn = `EMPLOYMENT CONTRACT TERMS

1. Working Schedule & Shifts
The Employee works on a part-time basis, with a flexible shift-based schedule organized at the agreed branch.
The maximum daily and weekly working hours are determined by the information recorded in the contract and must comply with the applicable working time rules and prevailing laws.
Shift registration, shift assignment, and shift swaps on WorkShift are subject to the working time limits agreed in the contract and the applicable working time rules. Where these limits differ, the system applies the lower limit for scheduling purposes.
Work schedules are published weekly by the Manager. The Employee may register for shifts, request shift swaps, or be assigned shifts according to the store's operational needs and system rules.
WorkShift does not support scheduling overtime on regular working days or organizing night shifts
Scheduling work on public holidays and Tet requires the Employee's consent and compliance with applicable legal requirements.
The Employee is responsible for monitoring and adhering to confirmed work schedules and submitting requests for leave, late arrival, early departure, or shift swaps in accordance with store management procedures, except in emergencies or where otherwise provided by law.

2. Attendance & Data Privacy
The Employee checks in at the beginning of each shift and checks out at the end of each shift through the WorkShift application.
The system uses facial verification and geolocation technology to assist in verifying attendance at the assigned branch.
Personal data is collected, processed, stored, and used for the intended purposes, within the necessary scope, and in accordance with applicable personal data protection laws.
The Employee is informed of the purposes of processing, types of data collected, scope of use, retention period, and rights relating to personal data. Consent is obtained where required by law.
The Employer and the system operator are responsible for implementing appropriate technical and organizational measures to protect personal data and prevent unauthorized access, use, or disclosure.
The Employee must not record attendance on behalf of others, spoof facial or location data, or interfere with attendance data without authorization.
In the event of technical errors or discrepancies in attendance data, the Employee has the right to request review, clarification, and correction in accordance with system procedures.

3. Compensation & Payroll
The Employee is paid an agreed hourly wage that is not lower than the statutory hourly minimum wage applicable to the workplace region under prevailing laws.
Wages are determined based on valid working time, the wage rate effective at the time of work, time for which wages are payable by law, and lawful supplementary payments.
Payroll is aggregated and reconciled on a weekly cycle from Monday to Sunday, based on confirmed attendance records.
Wages for work performed on public holidays and Tet are calculated in accordance with the law, at no less than 300% of the actual hourly wage for the work performed, excluding any public holiday or Tet wages to which the Employee is legally entitled, where applicable.
Time not worked is excluded from wage calculations, except for paid leave or other cases provided for by law.
The Employee may receive bonuses based on work performance, completion of duties, and lawful store policies. Monetary fines or wage reductions must not be imposed as a substitute for labor discipline.
Allowances and other supplementary payments, if any, are governed by lawful agreements between the Employer and the Employee.
Wage increases are considered based on work performance, mutual agreement, store compensation policies, and legal requirements.
When the regional minimum wage changes, the Employer is responsible for reviewing and adjusting wages, contract terms, or related agreements as necessary to ensure compliance with applicable laws.
Wage changes are made on the basis of lawful agreement or legal requirements and are recorded with their corresponding effective dates.
The method and timing of wage payments are agreed by both parties in the official employment contract in accordance with applicable laws.
WorkShift supports timesheet aggregation, payroll calculation, payslip issuance, and the recording of payment status confirmed by an authorized person. The system does not directly execute wage payment transactions.
The Employee has the right to review timesheets and payslips and request clarification or correction when discrepancies are identified.

4. Discipline & Contract Termination
The Employee is responsible for complying with internal labor regulations, work procedures, safety rules, and obligations agreed in the employment contract.
Violations may be recorded and communicated through WorkShift for management, reminders, and review of the Employee's responsibilities.
The number of warnings recorded in the system is used solely as information supporting management and does not automatically constitute legal grounds for disciplinary action or termination of employment.
Disciplinary action, unilateral termination, or termination of an employment contract must comply with applicable legal grounds, processes, procedures, and notice periods.
Legal procedures relating to labor discipline and termination of employment are carried out by the Employer outside WorkShift.
WorkShift supports the recording of reasons, information, and effective times of contract termination for the management of work schedules, attendance, access to related functions, and payroll.
Outstanding entitlements, wages, and obligations upon termination are settled in accordance with applicable laws.
Historical data relating to contracts, attendance, and wages is retained in accordance with management purposes and applicable laws on data retention and personal data protection.

5. Contract Execution & Management
Both parties are responsible for fulfilling all terms agreed in the official employment contract.
WorkShift supports the creation, management, and confirmation of contract information for shift registration, shift assignment, attendance tracking, and payroll calculation.
The Employee is responsible for reviewing contract information, including the contract duration, job position, hourly wage, working time limits, and related terms, before confirming it in the system.
If the information does not reflect the agreed terms, the Employee has the right to submit a change request for the Manager's review before the contract is approved.
Employee confirmation and Manager approval in WorkShift are internal operational management actions and do not automatically replace the formal execution of an employment contract in accordance with the law.
WorkShift does not provide digital signature or digital certificate functionality, or functionality for executing legally valid electronic employment contracts.
The official employment contract is executed between the Employer and the Employee outside WorkShift in a form that complies with applicable laws.
The Employer is responsible for providing and retaining the official employment contract and related legal documents. WorkShift retains only the information necessary to support operations within the scope of the system.
The contract duration is agreed by both parties. For fixed-term employment contracts, the duration must not exceed the limit prescribed by law.
Renewal, amendment, supplementation, replacement, or termination of the employment contract is carried out in accordance with lawful agreements between both parties and prevailing laws.

6. Material Liability & Compensation
The Employee is responsible for properly using and safeguarding assigned assets, equipment, and work tools, and for complying with the store's asset management rules.
If the Employee causes property damage, liability for compensation is determined based on fault, the extent of actual damage, circumstances, and legal grounds.
The Employer determines material liability and compensation amounts and carries out the related procedures in accordance with applicable laws.
WorkShift supports recording, internal operational approval, and tracking of compensation obligations that have been lawfully established.
Wage deductions to fulfill compensation obligations must be clearly communicated to the Employee, have a lawful basis, and must not exceed legally permitted limits.
For weekly payroll cycles, WorkShift applies a maximum compensation deduction of 30% of eligible weekly wages as an internal control rule.
The Employer is responsible for determining and controlling total actual deductions in accordance with the statutory monthly wage deduction limit after mandatory insurance contributions and personal income tax.
Outstanding compensation obligations may be carried forward to subsequent payroll cycles in accordance with applicable laws until the obligations are fulfilled.
The Employee has the right to know the reason for compensation, the amount payable, the amount deducted, and the remaining balance, and to request clarification or review when discrepancies are identified.

7. Rest Periods & Leave Entitlements
The Employee is entitled to breaks during working hours, rest between shifts, weekly rest, and other leave entitlements subject to applicable conditions and legal requirements.
Work schedules must comply with the working time limits agreed in the contract, applicable working time rules, and legal requirements relating to rest periods.
The Employee is entitled to public holidays and Tet holidays with full pay in accordance with applicable laws. The number of public holidays and Tet holidays is determined by the regulations in force at the relevant time.
For part-time employment and flexible work schedules, rest periods and wages payable during leave are determined in accordance with lawful agreements between both parties and applicable laws.
The Employee may submit leave requests through WorkShift for the Manager to review and process in accordance with store procedures.
Paid annual leave, paid personal leave, and other paid leave entitlements outside the functional scope of WorkShift are managed, calculated, and settled by the Employer outside the system.
Internal rules concerning deadlines, the number of leave requests, or the functional scope of WorkShift do not waive or restrict the Employee's lawful rights to rest and paid leave.

8. Occupational Safety & Protective Equipment
The Employer is responsible for providing safe and hygienic working conditions, instructions on occupational safety procedures, and necessary protective equipment appropriate to the nature of the work.
The Employee is responsible for following safety instructions, operating procedures, and hygiene rules, and for using assigned equipment for its intended purposes.
The Employee must promptly notify the Manager of safety hazards, incidents, equipment damage, or situations that may cause harm at the workplace.
Rights, obligations, and responsibilities concerning occupational safety and hygiene are fulfilled in accordance with prevailing laws.
The provision and management of protective equipment and the implementation of occupational safety measures are the responsibility of the Employer and are carried out outside WorkShift.

9. Training & Professional Development
The Employer is responsible for instructing the Employee on job duties, operating procedures, customer service standards, and skills necessary for the job position.
The Employee is responsible for participating in necessary orientation and training activities, developing skills, and performing duties as agreed.
The organization of training, assessment of training outcomes, and skills development are carried out in accordance with store policies and agreements between both parties.
Vocational training, training costs, and training commitments, if any, are governed by separate agreements and applicable laws.
WorkShift does not directly manage training programs, training costs, or the Employee's professional development records.

10. Insurance & Financial Obligations
Participation in, contributions to, and entitlements under social insurance, health insurance, and unemployment insurance are subject to the statutory eligibility requirements, conditions, and contribution rates.
The Employer and the Employee are responsible for fulfilling their respective insurance obligations.
The assessment, declaration, withholding, and fulfillment of personal income tax obligations and related financial obligations are carried out in accordance with prevailing laws.
WorkShift does not directly perform registration, declaration, calculation, payment, or settlement of social insurance, health insurance, or unemployment insurance benefits.
WorkShift does not support personal income tax calculations, family circumstance deductions, tax finalization, or other advanced financial and legal obligations.
Insurance, tax, and financial obligations outside the scope of the system are handled by the Employer and the Employee outside WorkShift in accordance with applicable laws.
The absence of support for these operations in WorkShift does not alter, restrict, or waive the lawful rights and obligations of either party.`;

    if (btnFillTermsVi && contractTermsInput) {
        btnFillTermsVi.addEventListener('click', () => {
            contractTermsInput.value = defaultTermsVi;
            contractTermsInput.dispatchEvent(new Event('input', { bubbles: true }));
        });
    }

    if (btnFillTermsEn && contractTermsInput) {
        btnFillTermsEn.addEventListener('click', () => {
            contractTermsInput.value = defaultTermsEn;
            contractTermsInput.dispatchEvent(new Event('input', { bubbles: true }));
        });
    }

    async function loadStaffOptions(mode) {
        if (cache[mode]) {
            renderOptions(cache[mode], mode);
            return;
        }

        if (staffSelect) {
            staffSelect.disabled = true;
            staffSelect.innerHTML = '<option value="">Loading staff list...</option>';
        }

        try {
            const resp = await fetch(`/ManagerContracts/StaffOptions?mode=${encodeURIComponent(mode)}`);
            if (resp.ok) {
                const data = await resp.json();
                cache[mode] = data;
                renderOptions(data, mode);
            } else {
                renderError();
            }
        } catch {
            renderError();
        } finally {
            if (staffSelect) staffSelect.disabled = false;
        }
    }

    function renderOptions(options, mode) {
        if (!staffSelect) return;
        const isRenewal = mode === 'RENEWAL';
        staffSelect.innerHTML = '<option value="">-- Select Staff Member --</option>';

        if (options && options.length > 0) {
            options.forEach(opt => {
                const el = document.createElement('option');
                el.value = opt.staffUserId;
                el.dataset.contractId = opt.currentContractId || '';
                el.dataset.contractNumber = opt.currentContractNumber || '';
                el.dataset.position = opt.currentPosition || '';
                el.dataset.startDate = opt.currentStartDate || '';
                el.dataset.endDate = opt.currentEndDate || '';
                el.dataset.hourlyRate = opt.currentHourlyRate != null ? Number(opt.currentHourlyRate).toLocaleString('vi-VN') : '';
                el.dataset.hourlyRateRaw = opt.currentHourlyRate != null ? opt.currentHourlyRate : '';
                el.dataset.maxDailyHours = opt.currentMaxDailyWorkingHours != null ? opt.currentMaxDailyWorkingHours : '';
                el.dataset.maxWeeklyHours = opt.currentMaxWeeklyWorkingHours != null ? opt.currentMaxWeeklyWorkingHours : '';
                el.dataset.contractTerms = opt.currentContractTerms || '';
                el.dataset.daysLeft = opt.daysUntilExpiration != null ? opt.daysUntilExpiration : '';
                el.dataset.category = opt.expirationCategory || '';

                if (isRenewal && opt.currentContractNumber) {
                    let badge = '';
                    if (opt.expirationCategory === 'EXPIRED') {
                        badge = `🔴 Expired (${Math.abs(opt.daysUntilExpiration || 0)}d ago)`;
                    } else if (opt.expirationCategory === 'URGENT') {
                        badge = `🔴 Expires in ${opt.daysUntilExpiration}d`;
                    } else if (opt.expirationCategory === 'UPCOMING') {
                        badge = `🟡 Expires in ${opt.daysUntilExpiration}d`;
                    } else if (opt.expirationCategory === 'LONG_TERM') {
                        badge = `🟢 Active (${opt.daysUntilExpiration}d left)`;
                    } else if (opt.expirationCategory === 'INDEFINITE') {
                        badge = '🟢 Active (Indefinite)';
                    }
                    const badgePrefix = badge ? badge + ' • ' : '';
                    const posSuffix = opt.currentPosition ? ' - ' + opt.currentPosition : '';
                    el.textContent = `${badgePrefix}${opt.fullName} (${opt.currentContractNumber}${posSuffix})`;
                } else {
                    const posSuffix = opt.currentPosition ? ` (${opt.currentPosition})` : '';
                    el.textContent = `${opt.fullName}${posSuffix}`;
                }

                staffSelect.appendChild(el);
            });
            if (noStaffWarning) noStaffWarning.classList.add('hidden');
            if (button) button.disabled = false;
        } else {
            if (noStaffWarning) noStaffWarning.classList.remove('hidden');
            if (button) button.disabled = true;
        }
        onStaffSelected();
    }

    function renderError() {
        if (!staffSelect) return;
        staffSelect.innerHTML = '<option value="">Failed to load staff list</option>';
        if (noStaffWarning) noStaffWarning.classList.remove('hidden');
        if (button) button.disabled = true;
    }

    let currentSuggestedStartDate = '';

    function onStaffSelected() {
        if (!staffSelect) return;
        const opt = staffSelect.options[staffSelect.selectedIndex];
        const isRenewal = Boolean(radioRenewal && radioRenewal.checked);

        if (opt && opt.value) {
            // Auto-fill position from selected staff
            const staffPos = opt.dataset.position || '';
            if (position) {
                position.value = staffPos;
            }

            if (isRenewal && replacesContractInput) {
                replacesContractInput.value = opt.dataset.contractId || '';
                updateGuidanceCard(opt);
                applyRenewalContractWage(opt);
                applyWorkingHoursForSelection(opt);
            } else {
                if (replacesContractInput) replacesContractInput.value = '';
                if (renewalGuidanceCard) renewalGuidanceCard.classList.add('hidden');
                clearStartDateGuidance();
                applyNewContractWage();
                applyWorkingHoursForSelection(null);
            }
        } else {
            if (position) {
                position.value = '';
            }
            if (replacesContractInput) replacesContractInput.value = '';
            if (renewalGuidanceCard) renewalGuidanceCard.classList.add('hidden');
            clearStartDateGuidance();
            if (isRenewal) {
                applyRenewalContractWage(null);
            } else {
                applyNewContractWage();
            }
            applyWorkingHoursForSelection(null);
        }
    }

    function updateGuidanceCard(opt) {
        if (!renewalGuidanceCard || !opt || !opt.dataset.contractId) {
            if (renewalGuidanceCard) renewalGuidanceCard.classList.add('hidden');
            return;
        }

        renewalGuidanceCard.classList.remove('hidden');

        const contractNum = opt.dataset.contractNumber || 'N/A';
        const pos = opt.dataset.position || 'N/A';
        const wage = opt.dataset.hourlyRate ? `${opt.dataset.hourlyRate} ₫/h` : 'N/A';
        const startDate = opt.dataset.startDate || '';
        const endDate = opt.dataset.endDate || '';
        const daysLeft = opt.dataset.daysLeft !== '' ? Number.parseInt(opt.dataset.daysLeft, 10) : null;
        const category = opt.dataset.category || 'LONG_TERM';

        if (snapshotContractNumber) snapshotContractNumber.textContent = contractNum;
        if (snapshotPosition) snapshotPosition.textContent = pos;
        if (pos && position) {
            if (position.tagName === 'INPUT') {
                position.value = pos;
            } else if (position.tagName === 'SELECT') {
                let matched = false;
                for (let i = 0; i < position.options.length; i++) {
                    if (position.options[i].value.toLowerCase() === pos.toLowerCase()) {
                        position.selectedIndex = i;
                        matched = true;
                        break;
                    }
                }
                if (!matched && pos) {
                    const opt = new Option(`${pos} (Current)`, pos, true, true);
                    position.add(opt);
                }
            }
        }
        if (snapshotHourlyRate) snapshotHourlyRate.textContent = wage;

        // Auto-fill Contract Terms from previous contract
        if (contractTermsInput && opt.dataset.contractTerms) {
            contractTermsInput.value = opt.dataset.contractTerms;
        }

        let termText = '';
        if (startDate && endDate) {
            termText = `${startDate} → ${endDate}`;
        } else if (startDate) {
            termText = `Since ${startDate} (Indefinite)`;
        } else {
            termText = 'Active Contract';
        }
        if (snapshotTerm) snapshotTerm.textContent = termText;

        // Calculate suggested start date
        let suggested = todayStr;
        if (endDate) {
            const nextDay = addDays(endDate, 1);
            if (category !== 'EXPIRED' && nextDay >= todayStr) {
                suggested = nextDay;
            }
        }

        currentSuggestedStartDate = suggested;

        if (btnApplySuggestedDateText) {
            btnApplySuggestedDateText.textContent = `Apply Start Date: ${suggested}`;
        }

        // Auto-fill StartDate if empty
        if (start && !start.value) {
            start.value = suggested;
        }

        // Configure Guidance Card theme and messages
        renewalGuidanceCard.className = 'rounded-2xl border transition-all duration-200 overflow-hidden';
        if (category === 'EXPIRED') {
            renewalGuidanceCard.classList.add('border-rose-300', 'bg-rose-50/50');
            setGuidanceBadge('bg-rose-100', 'text-rose-800', 'border-rose-200', '🔴 Expired', `Expired ${Math.abs(daysLeft || 0)} days ago`);
            setGuidanceIcon('error', 'bg-rose-600', 'text-white');
            setGuidanceMessage('bg-rose-100/70', 'text-rose-900',
                `The previous contract has already expired. Create an immediate renewal starting today (${todayStr}) or an upcoming date to restore active contract status.`);
        } else if (category === 'URGENT') {
            renewalGuidanceCard.classList.add('border-rose-300', 'bg-rose-50/40');
            setGuidanceBadge('bg-rose-100', 'text-rose-800', 'border-rose-200', '🔴 Urgent Renewal', `Expires in ${daysLeft} days`);
            setGuidanceIcon('warning', 'bg-rose-600', 'text-white');
            setGuidanceMessage('bg-rose-100/70', 'text-rose-900',
                `Urgent renewal needed! The current contract expires on ${endDate}. To prevent service disruption, the new contract is recommended to start seamlessly on ${suggested} (the day immediately following expiration).`);
        } else if (category === 'UPCOMING') {
            renewalGuidanceCard.classList.add('border-amber-300', 'bg-amber-50/40');
            setGuidanceBadge('bg-amber-100', 'text-amber-900', 'border-amber-200', '🟡 Renewal Window', `Expires in ${daysLeft} days`);
            setGuidanceIcon('schedule', 'bg-amber-500', 'text-white');
            setGuidanceMessage('bg-amber-100/70', 'text-amber-900',
                `Ideal 15–30 day renewal window. Preparing this renewal now provides ample time for staff review and ensures seamless continuation on ${suggested}.`);
        } else {
            // LONG_TERM or INDEFINITE
            renewalGuidanceCard.classList.add('border-emerald-200', 'bg-emerald-50/30');
            const statusLabel = category === 'INDEFINITE' ? 'Indefinite Term' : `${daysLeft} days remaining`;
            setGuidanceBadge('bg-emerald-100', 'text-emerald-900', 'border-emerald-200', '🟢 Replacement / Promotion', statusLabel);
            setGuidanceIcon('upgrade', 'bg-emerald-600', 'text-white');
            setGuidanceMessage('bg-emerald-100/70', 'text-emerald-900',
                `The current contract is still active. Creating a replacement contract allows for early role promotion, position adjustment, or wage revision. The new terms will take effect on your chosen Start Date and supersede the current contract.`);
        }

        updateStartDateGuidance();
    }

    function setGuidanceBadge(bg, text, border, iconText, detail) {
        if (!guidanceStatusBadge) return;
        guidanceStatusBadge.className = `inline-flex items-center gap-1.5 px-2.5 py-0.5 rounded-full text-xs font-semibold ${bg} ${text} border ${border}`;
        guidanceStatusBadge.textContent = `${iconText} • ${detail}`;
    }

    function setGuidanceIcon(iconName, bg, text) {
        if (!guidanceIcon || !guidanceIconBox) return;
        guidanceIcon.textContent = iconName;
        guidanceIconBox.className = `w-9 h-9 rounded-xl flex items-center justify-center shrink-0 shadow-sm ${bg} ${text}`;
    }

    function setGuidanceMessage(bg, text, message) {
        if (!guidanceMessageBox || !guidanceMessageText) return;
        guidanceMessageBox.className = `p-3.5 rounded-xl text-xs leading-relaxed flex items-start gap-2.5 ${bg} ${text}`;
        guidanceMessageText.textContent = message;
    }

    function clearStartDateGuidance() {
        if (startDateTip) {
            startDateTip.textContent = '';
            startDateTip.classList.add('hidden');
        }
        if (startDateGuidanceNote) {
            startDateGuidanceNote.textContent = '';
        }
    }

    function updateStartDateGuidance() {
        if (!start || !radioRenewal || !radioRenewal.checked || !staffSelect) {
            clearStartDateGuidance();
            return;
        }

        const opt = staffSelect.options[staffSelect.selectedIndex];
        if (!opt || !opt.dataset.contractId) {
            clearStartDateGuidance();
            return;
        }

        const val = start.value;
        const oldEnd = opt.dataset.endDate;

        if (!val) {
            clearStartDateGuidance();
            return;
        }

        if (startDateTip) startDateTip.classList.remove('hidden');

        if (oldEnd) {
            const nextDay = addDays(oldEnd, 1);
            if (val === nextDay) {
                if (startDateTip) {
                    startDateTip.className = 'text-[11px] font-semibold text-emerald-600 inline-flex items-center gap-1';
                    startDateTip.textContent = '✨ Seamless Continuation';
                }
                if (startDateGuidanceNote) {
                    startDateGuidanceNote.textContent = `Continuous renewal: Starts the very next day after old contract ends (${oldEnd}).`;
                }
            } else if (val <= oldEnd) {
                if (startDateTip) {
                    startDateTip.className = 'text-[11px] font-semibold text-indigo-600 inline-flex items-center gap-1';
                    startDateTip.textContent = '⚡ Mid-Term Replacement';
                }
                if (startDateGuidanceNote) {
                    startDateGuidanceNote.textContent = `Replacement mode: Will take effect on ${val} and supersede the current contract.`;
                }
            } else {
                if (startDateTip) {
                    startDateTip.className = 'text-[11px] font-semibold text-amber-600 inline-flex items-center gap-1';
                    startDateTip.textContent = '⚠️ Gap Notice';
                }
                if (startDateGuidanceNote) {
                    startDateGuidanceNote.textContent = `Notice: There is a gap between the old contract end date (${oldEnd}) and new start date (${val}).`;
                }
            }
        } else {
            if (startDateTip) {
                startDateTip.className = 'text-[11px] font-semibold text-indigo-600 inline-flex items-center gap-1';
                startDateTip.textContent = '⚡ Replacement Mode';
            }
            if (startDateGuidanceNote) {
                startDateGuidanceNote.textContent = `Will supersede the existing indefinite contract starting on ${val}.`;
            }
        }
    }

    if (btnApplySuggestedDate) {
        btnApplySuggestedDate.addEventListener('click', () => {
            if (start && currentSuggestedStartDate) {
                start.value = currentSuggestedStartDate;
                start.dispatchEvent(new Event('input', { bubbles: true }));
                start.focus();
                start.classList.add('ring-2', 'ring-emerald-500');
                setTimeout(() => start.classList.remove('ring-2', 'ring-emerald-500'), 800);
            }
        });
    }

    if (staffSelect) {
        staffSelect.addEventListener('change', onStaffSelected);
    }

    if (radioNew) {
        radioNew.addEventListener('change', () => {
            if (radioNew.checked) {
                isUserCustomRate = false;
                isUserCustomHours = false;
                updateModeStyles();
                applyNewContractWage();
                applyWorkingHoursForSelection(null);
                void loadStaffOptions('NEW');
            }
        });
    }

    if (radioRenewal) {
        radioRenewal.addEventListener('change', () => {
            if (radioRenewal.checked) {
                isUserCustomRate = false;
                isUserCustomHours = false;
                updateModeStyles();
                applyRenewalContractWage(null);
                applyWorkingHoursForSelection(null);
                void loadStaffOptions('RENEWAL');
            }
        });
    }

    function validate() {
        if (start && start.value && start.value < todayStr) {
            start.setCustomValidity('The contract start date cannot be in the past. It must be today or a future date.');
        } else if (start) {
            start.setCustomValidity('');
        }

        if (end && start) {
            end.setCustomValidity(end.value && start.value && end.value <= start.value ? 'End date must be later than start date.' : '');
        }
        if (position) {
            position.setCustomValidity(position.value.trim() ? '' : 'Please enter employee position.');
        }

        if (hourlyRateInput && regionalWage > 0) {
            const rate = parseFloat(hourlyRateInput.value);
            if (!rate || isNaN(rate)) {
                hourlyRateInput.setCustomValidity('Please enter an hourly rate.');
            } else if (rate < regionalWage) {
                hourlyRateInput.setCustomValidity(`Hourly rate cannot be lower than the regional minimum wage (${Number(regionalWage).toLocaleString('vi-VN')} ₫/h).`);
            } else {
                hourlyRateInput.setCustomValidity('');
            }
        }

        validateWorkingHours();
    }

    [start, end, position].filter(Boolean).forEach(input => input.addEventListener('input', () => {
        validate();
        updateStartDateGuidance();
    }));

    if (start) {
        start.addEventListener('change', () => {
            validate();
            updateStartDateGuidance();
            void refreshApplicableWorkingRule();
        });
    }

    let submitting = false;
    if (form) {
        form.addEventListener('submit', event => {
            updateWageDisplayAndValidation();
            validate();
            if (submitting || !form.reportValidity()) {
                event.preventDefault();
                return;
            }
            submitting = true;
            if (button) {
                button.disabled = true;
                button.textContent = 'Saving…';
            }
        });
    }

    window.addEventListener('pageshow', () => {
        submitting = false;
        updateModeStyles();
        onStaffSelected();
    });

    // Initialize on load
    void Promise.all([ensureRegionalWage(), refreshApplicableWorkingRule()]).then(() => {
        updateModeStyles();
        onStaffSelected();
        validate();
    });
})();

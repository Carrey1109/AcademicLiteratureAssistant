window.setupPrettyMonthDropdown = function (instance) {
    const nativeSelect = instance.monthElements?.[0];
    if (!nativeSelect || nativeSelect.dataset.prettyBound === '1') return;
    nativeSelect.dataset.prettyBound = '1';

    const arabicMonths = [
        "1月", "2月", "3月", "4月", "5月", "6月",
        "7月", "8月", "9月", "10月", "11月", "12月"
    ];
    nativeSelect.style.display = 'none';

    const wrap = document.createElement('div');
    wrap.className = 'fp-month-picker-wrap';

    const triggerBtn = document.createElement('button');
    triggerBtn.type = 'button';
    triggerBtn.className = 'fp-month-trigger';

    const menu = document.createElement('div');
    menu.className = 'fp-month-menu shadow';

    const monthButtons = arabicMonths.map((label, idx) => {
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'fp-month-option';
        btn.textContent = label;
        btn.addEventListener('click', (e) => {
            e.stopPropagation();
            instance.changeMonth(idx, false);
            closeMenu();
        });
        menu.appendChild(btn);
        return btn;
    });

    function closeMenu() {
        menu.classList.remove('show');
        triggerBtn.classList.remove('open');
    }

    function syncMonthUI() {
        const current = instance.currentMonth;
        triggerBtn.innerHTML = `
            <span>${arabicMonths[current]}</span>
            <svg xmlns="http://www.w3.org/2000/svg" width="12" height="12" fill="currentColor" viewBox="0 0 16 16" class="fp-month-caret">
                <path d="M7.247 11.14 2.451 5.658C1.885 5.013 2.345 4 3.204 4h9.592a1 1 0 0 1 .753 1.659l-4.796 5.48a1 1 0 0 1-1.506 0z"/>
            </svg>`;
        monthButtons.forEach((btn, idx) => btn.classList.toggle('active', idx === current));
    }

    triggerBtn.addEventListener('click', (e) => {
        e.stopPropagation();
        const isOpen = menu.classList.toggle('show');
        triggerBtn.classList.toggle('open', isOpen);
    });

    const onOutsideClick = (e) => {
        if (!wrap.contains(e.target)) closeMenu();
    };
    instance.calendarContainer.addEventListener('click', onOutsideClick);
    document.addEventListener('click', onOutsideClick);

    wrap.append(triggerBtn, menu);
    nativeSelect.parentNode.insertBefore(wrap, nativeSelect.nextSibling);

    instance.config.onMonthChange.push(syncMonthUI);
    instance.config.onOpen.push(() => {
        closeMenu();
        syncMonthUI();
    });
    syncMonthUI();
};

window.initPrettyDateTimeRange = function (startSelector, endSelector, onChangeCallback) {
    if (flatpickr.l10ns.zh_tw) {
        const months = [
            "1月", "2月", "3月", "4月", "5月", "6月",
            "7月", "8月", "9月", "10月", "11月", "12月"
        ];
        flatpickr.l10ns.zh_tw.months.longhand = months;
        flatpickr.l10ns.zh_tw.months.shorthand = months;
    }

    const cfg = {
        enableTime: true,
        time_24hr: true,
        dateFormat: "Y-m-d\\TH:i", // 供 applyInboxFilter() 比對 data-datetime 使用
        altInput: true,
        altFormat: "Y/m/d H:i",    // 畫面上顯示的格式
        locale: "zh_tw",
        onReady: (_d, _s, inst) => window.setupPrettyMonthDropdown(inst),
        onChange: () => {
            if (typeof onChangeCallback === 'function') onChangeCallback();
        }
    };

    const startEl = document.querySelector(startSelector);
    const endEl = document.querySelector(endSelector);
    return {
        start: startEl ? flatpickr(startEl, cfg) : null,
        end: endEl ? flatpickr(endEl, cfg) : null
    };
};
/* =====================================================================
   Stadium — front-end behaviour (plain JavaScript, no framework)
   ===================================================================== */
(function () {
    'use strict';

    var $ = function (sel, root) { return (root || document).querySelector(sel); };
    var $$ = function (sel, root) { return Array.prototype.slice.call((root || document).querySelectorAll(sel)); };

    function icons() { if (window.lucide) window.lucide.createIcons(); }

    function escapeHtml(s) {
        return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    /* ---------------- Toasts (dark pill, top-right) ---------------- */
    function toast(message, isError) {
        var box = $('#toasts');
        if (!box || !message) return;
        var el = document.createElement('div');
        el.className = 'toast' + (isError ? ' is-error' : '');
        el.setAttribute('role', 'status');
        el.innerHTML = '<i data-lucide="' + (isError ? 'x-circle' : 'check-circle-2') + '"></i><span>' + escapeHtml(message) + '</span>';
        box.appendChild(el);
        icons();
        setTimeout(function () {
            el.classList.add('is-leaving');
            setTimeout(function () { el.remove(); }, 220);
        }, 4000);
    }
    window.stadiumToast = toast;

    /* ---------------- Sidebar: pin, drawer ---------------- */
    function initSidebar() {
        var shell = $('#shell');
        if (!shell) return;
        var pinBtn = $('[data-sidebar-pin]');
        var KEY = 'stadium.sidebarPinned';

        function setPinned(on) {
            shell.classList.toggle('is-pinned', on);
            document.documentElement.classList.remove('pin-early');
            if (pinBtn) {
                pinBtn.setAttribute('aria-pressed', on ? 'true' : 'false');
                pinBtn.title = on ? 'Unpin sidebar' : 'Pin sidebar';
                pinBtn.innerHTML = '<i data-lucide="' + (on ? 'pin-off' : 'pin') + '"></i>';
                icons();
            }
            try { localStorage.setItem(KEY, on ? '1' : '0'); } catch (e) { }
        }

        var pinned = false;
        try { pinned = localStorage.getItem(KEY) === '1'; } catch (e) { }
        setPinned(pinned);
        if (pinBtn) pinBtn.addEventListener('click', function () { setPinned(!shell.classList.contains('is-pinned')); });

        $$('[data-drawer-open]').forEach(function (b) {
            b.addEventListener('click', function () { shell.classList.add('drawer-open'); });
        });
        $$('[data-drawer-close]').forEach(function (b) {
            b.addEventListener('click', function () { shell.classList.remove('drawer-open'); });
        });
        document.addEventListener('keydown', function (e) {
            if (e.key === 'Escape') shell.classList.remove('drawer-open');
        });
    }

    /* ---------------- User menu ---------------- */
    function initUserMenu() {
        var btn = $('[data-usermenu]');
        if (!btn) return;
        var drop = btn.parentElement.querySelector('.user-drop');
        function close() { drop.hidden = true; btn.setAttribute('aria-expanded', 'false'); }
        btn.addEventListener('click', function (e) {
            e.stopPropagation();
            drop.hidden = !drop.hidden;
            btn.setAttribute('aria-expanded', drop.hidden ? 'false' : 'true');
        });
        document.addEventListener('click', function (e) { if (!drop.contains(e.target)) close(); });
        document.addEventListener('keydown', function (e) { if (e.key === 'Escape') close(); });
    }

    /* ---------------- Modals (native <dialog>) ---------------- */
    function initModals() {
        // Open: <button data-modal-open="dialogId" data-set-x="value">
        document.addEventListener('click', function (e) {
            var opener = e.target.closest('[data-modal-open]');
            if (opener) {
                var dlg = document.getElementById(opener.getAttribute('data-modal-open'));
                if (!dlg) return;
                e.preventDefault();
                // Copy data-fill-* values into fields with matching data-fill name
                Array.prototype.forEach.call(opener.attributes, function (a) {
                    if (a.name.indexOf('data-fill-') === 0) {
                        var key = a.name.substring(10);
                        $$('[data-fill="' + key + '"]', dlg).forEach(function (t) {
                            if ('value' in t && t.tagName !== 'SPAN' && t.tagName !== 'STRONG' && t.tagName !== 'H2') t.value = a.value;
                            else t.textContent = a.value;
                        });
                    }
                });
                // Tone of the confirm button (approve / reject)
                var tone = opener.getAttribute('data-confirm-class');
                var ok = $('[data-confirm-btn]', dlg);
                if (tone && ok) ok.className = 'btn ' + tone;
                dlg.dispatchEvent(new CustomEvent('stadium:open', { detail: opener }));
                dlg.showModal();
                var first = $('textarea, input[type=search], select, input:not([type=hidden])', dlg);
                if (first) first.focus();
                return;
            }
            var closer = e.target.closest('[data-modal-close]');
            if (closer) {
                var d = closer.closest('dialog');
                if (d) d.close();
            }
        });

        // Click on the dark backdrop closes the dialog
        $$('dialog.modal').forEach(function (dlg) {
            dlg.addEventListener('click', function (e) { if (e.target === dlg) dlg.close(); });
        });

        // Destructive confirm: <form data-confirm="Delete document “x.pdf”?">
        var confirmDlg = $('#confirmDialog');
        var pendingForm = null;
        document.addEventListener('submit', function (e) {
            var form = e.target;
            if (!form.hasAttribute('data-confirm') || form.dataset.confirmed === '1' || !confirmDlg) return;
            e.preventDefault();
            pendingForm = form;
            $('#confirmMessage').textContent = form.getAttribute('data-confirm');
            $('#confirmTitle').textContent = form.getAttribute('data-confirm-title') || 'Please confirm';
            $('#confirmOk').textContent = form.getAttribute('data-confirm-ok') || 'Confirm';
            $('#confirmWarn').hidden = form.hasAttribute('data-confirm-reversible');
            confirmDlg.showModal();
            $('#confirmOk').focus();
        }, true);
        if (confirmDlg) {
            $('#confirmOk').addEventListener('click', function () {
                if (!pendingForm) return;
                pendingForm.dataset.confirmed = '1';
                confirmDlg.close();
                pendingForm.submit();
            });
        }
    }

    /* ---------------- Count-up numbers ---------------- */
    function initCountUp() {
        var els = $$('[data-count]');
        if (!els.length) return;
        function run(el) {
            var target = parseInt(el.getAttribute('data-count'), 10) || 0;
            if (target === 0) { el.textContent = '0'; return; }
            var start = null, duration = 900;
            function step(ts) {
                if (!start) start = ts;
                var p = Math.min((ts - start) / duration, 1);
                var eased = 1 - Math.pow(1 - p, 3);
                el.textContent = Math.round(target * eased).toLocaleString('en-US');
                if (p < 1) requestAnimationFrame(step);
            }
            requestAnimationFrame(step);
        }
        if (!('IntersectionObserver' in window)) return;
        var io = new IntersectionObserver(function (entries) {
            entries.forEach(function (en) {
                if (en.isIntersecting) { run(en.target); io.unobserve(en.target); }
            });
        }, { threshold: .3 });
        els.forEach(function (el) { el.textContent = '0'; io.observe(el); });
    }

    /* ---------------- Tables: sort, quick filter, group filter, pagination ---------------- */
    function initTables() {
        $$('table[data-table]').forEach(function (table) {
            var tbody = table.tBodies[0];
            if (!tbody) return;
            var pageSize = parseInt(table.getAttribute('data-page-size'), 10) || 10;
            var rows = $$('tr[data-row]', tbody);
            var emptyRow = $('tr[data-empty]', tbody);
            var page = 1, sortIdx = -1, sortDir = 1, text = '', group = '';

            // Pager after the table wrapper
            var host = table.closest('.table-wrap') || table;
            var pager = document.createElement('div');
            pager.className = 'pager';
            host.parentNode.insertBefore(pager, host.nextSibling);

            function cellValue(row, idx) {
                var cell = row.cells[idx];
                if (!cell) return '';
                return cell.getAttribute('data-value') || cell.textContent.trim().toLowerCase();
            }

            function visibleRows() {
                return rows.filter(function (r) {
                    var okText = !text || r.textContent.toLowerCase().indexOf(text) >= 0;
                    var okGroup = !group || (' ' + (r.getAttribute('data-groups') || '') + ' ').indexOf(' ' + group + ' ') >= 0;
                    return okText && okGroup;
                });
            }

            function render() {
                var list = visibleRows();
                if (sortIdx >= 0) {
                    list.sort(function (a, b) {
                        var x = cellValue(a, sortIdx), y = cellValue(b, sortIdx);
                        var nx = parseFloat(x), ny = parseFloat(y);
                        if (!isNaN(nx) && !isNaN(ny) && /^-?[\d.]+$/.test(x) && /^-?[\d.]+$/.test(y)) return (nx - ny) * sortDir;
                        return x.localeCompare(y) * sortDir;
                    });
                    list.forEach(function (r) { tbody.appendChild(r); });
                }
                var pages = Math.max(1, Math.ceil(list.length / pageSize));
                if (page > pages) page = pages;
                rows.forEach(function (r) { r.hidden = true; r.classList.add('is-paged-out'); });
                list.slice((page - 1) * pageSize, page * pageSize).forEach(function (r) { r.hidden = false; r.classList.remove('is-paged-out'); });
                if (emptyRow) emptyRow.hidden = list.length > 0;

                pager.innerHTML =
                    '<span>Page <span class="mono">' + page + '</span> of <span class="mono">' + pages + '</span> · <span class="mono">' + list.length + '</span> records</span>' +
                    '<span class="pager-btns">' +
                    '<button type="button" class="btn btn-secondary btn-sm" data-p="prev"' + (page <= 1 ? ' disabled' : '') + '>Previous</button>' +
                    '<button type="button" class="btn btn-secondary btn-sm" data-p="next"' + (page >= pages ? ' disabled' : '') + '>Next</button></span>';

                var counter = document.querySelector('[data-count-for="' + table.id + '"]');
                if (counter) counter.textContent = list.length;
            }

            pager.addEventListener('click', function (e) {
                var b = e.target.closest('[data-p]');
                if (!b) return;
                page += b.getAttribute('data-p') === 'next' ? 1 : -1;
                render();
            });

            // Sortable headers ▲ ▼ ⇅
            $$('th[data-sort]', table).forEach(function (th) {
                var ind = document.createElement('span');
                ind.className = 'sort-ind';
                ind.textContent = '⇅';
                th.appendChild(ind);
                th.setAttribute('tabindex', '0');
                th.setAttribute('aria-sort', 'none');
                function sort() {
                    var idx = th.cellIndex;
                    sortDir = sortIdx === idx ? -sortDir : 1;
                    sortIdx = idx;
                    $$('th[data-sort]', table).forEach(function (o) {
                        o.querySelector('.sort-ind').textContent = '⇅';
                        o.setAttribute('aria-sort', 'none');
                    });
                    ind.textContent = sortDir === 1 ? '▲' : '▼';
                    th.setAttribute('aria-sort', sortDir === 1 ? 'ascending' : 'descending');
                    render();
                }
                th.addEventListener('click', sort);
                th.addEventListener('keydown', function (e) { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); sort(); } });
            });

            // Quick text filter: <input data-table-filter="tableId">
            $$('[data-table-filter="' + table.id + '"]').forEach(function (inp) {
                inp.addEventListener('input', function () { text = inp.value.trim().toLowerCase(); page = 1; render(); });
            });

            // Group filter tiles / chips: <button data-table-group="tableId" data-group="approved">
            $$('[data-table-group="' + table.id + '"]').forEach(function (btn) {
                btn.addEventListener('click', function () {
                    group = btn.getAttribute('data-group') || '';
                    $$('[data-table-group="' + table.id + '"]').forEach(function (o) {
                        o.classList.toggle('active', o === btn);
                        o.setAttribute('aria-pressed', o === btn ? 'true' : 'false');
                    });
                    page = 1;
                    render();
                });
            });

            render();
        });
    }

    /* ---------------- Collapsible panels ---------------- */
    function initCollapsibles() {
        $$('[data-collapse]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                var card = btn.closest('.card');
                var collapsed = card.classList.toggle('is-collapsed');
                btn.setAttribute('aria-expanded', collapsed ? 'false' : 'true');
            });
        });
    }

    /* ---------------- Forms: file names, drop zones, char counters, password toggle ---------------- */
    function initForms() {
        document.addEventListener('change', function (e) {
            if (e.target.matches('input[type=file]')) showFiles(e.target);
        });

        function showFiles(input) {
            var holder = input.closest('.field, form');
            var list = holder ? holder.querySelector('.selected-files') : null;
            if (!list) return;
            var names = Array.prototype.map.call(input.files, function (f) { return f.name; });
            list.textContent = names.length ? 'Selected: ' + names.join(', ') : '';
        }

        $$('.dropzone').forEach(function (zone) {
            var input = $('input[type=file]', zone);
            ['dragenter', 'dragover'].forEach(function (ev) {
                zone.addEventListener(ev, function (e) { e.preventDefault(); zone.classList.add('is-over'); });
            });
            ['dragleave', 'drop'].forEach(function (ev) {
                zone.addEventListener(ev, function () { zone.classList.remove('is-over'); });
            });
            zone.addEventListener('drop', function (e) {
                e.preventDefault();
                if (!input || !e.dataTransfer.files.length) return;
                input.files = e.dataTransfer.files;
                showFiles(input);
            });
        });

        $$('textarea[maxlength]').forEach(function (ta) {
            if (ta.hasAttribute('data-no-count')) return;
            var max = ta.getAttribute('maxlength');
            var c = document.createElement('div');
            c.className = 'char-count';
            ta.insertAdjacentElement('afterend', c);
            function upd() { c.textContent = ta.value.length + ' / ' + max; }
            ta.addEventListener('input', upd);
            upd();
        });

        $$('[data-password-toggle]').forEach(function (btn) {
            btn.addEventListener('click', function () {
                var input = btn.parentElement.querySelector('input');
                var show = input.type === 'password';
                input.type = show ? 'text' : 'password';
                btn.setAttribute('aria-label', show ? 'Hide password' : 'Show password');
                btn.innerHTML = '<i data-lucide="' + (show ? 'eye-off' : 'eye') + '"></i>';
                icons();
            });
        });

        // Segmented buttons / language switch: just mark active
        $$('[data-seg]').forEach(function (group) {
            group.addEventListener('click', function (e) {
                var b = e.target.closest('button');
                if (!b) return;
                $$('button', group).forEach(function (o) { o.classList.toggle('active', o === b); o.setAttribute('aria-pressed', o === b); });
                group.dispatchEvent(new CustomEvent('seg-change', { detail: b.getAttribute('data-value') }));
            });
        });
    }

    /* ---------------- Landing slideshow (6 s, arrows) ---------------- */
    function initSlides() {
        var slides = $$('.slide');
        if (slides.length < 2) return;
        var i = 0, timer;
        function show(n) {
            slides[i].classList.remove('active');
            i = (n + slides.length) % slides.length;
            slides[i].classList.add('active');
        }
        function restart() { clearInterval(timer); timer = setInterval(function () { show(i + 1); }, 6000); }
        var prev = $('.slide-arrow.prev'), next = $('.slide-arrow.next');
        if (prev) prev.addEventListener('click', function () { show(i - 1); restart(); });
        if (next) next.addEventListener('click', function () { show(i + 1); restart(); });
        restart();
    }

    /* ---------------- Settings forms: "unsaved changes" dot ---------------- */
    function initDirtyForms() {
        $$('form[data-dirty-watch]').forEach(function (form) {
            var bar = $('.save-bar', form);
            var dirty = false;
            form.addEventListener('input', function () { dirty = true; if (bar) bar.classList.add('is-dirty'); });
            form.addEventListener('change', function () { dirty = true; if (bar) bar.classList.add('is-dirty'); });
            form.addEventListener('submit', function () { dirty = false; });
            window.addEventListener('beforeunload', function (e) { if (dirty) { e.preventDefault(); e.returnValue = ''; } });
        });
    }

    /* ---------------- Appearance: colour swatches ---------------- */
    function initSwatches() {
        var color = $('[data-color-input]');
        var hex = $('[data-color-hex]');
        if (!color || !hex) return;
        function set(v) {
            color.value = v; hex.value = v;
            $$('.swatch-btn').forEach(function (b) { b.classList.toggle('active', b.getAttribute('data-color') === v); });
            $$('[data-preview-accent]').forEach(function (el) { el.style.background = v; });
            hex.dispatchEvent(new Event('change', { bubbles: true }));
        }
        $$('.swatch-btn').forEach(function (b) { b.addEventListener('click', function () { set(b.getAttribute('data-color')); }); });
        color.addEventListener('input', function () { set(color.value); });
        hex.addEventListener('input', function () { if (/^#[0-9a-fA-F]{6}$/.test(hex.value)) { color.value = hex.value; $$('[data-preview-accent]').forEach(function (el) { el.style.background = hex.value; }); } });
    }

    /* ---------------- Public nav (mobile menu) ---------------- */
    function initPublicNav() {
        var btn = $('[data-pub-menu]');
        if (!btn) return;
        btn.addEventListener('click', function () { btn.closest('.pub-nav').classList.toggle('menu-open'); });
    }

    function money(n, cur) { return Math.round(n).toLocaleString('en-US') + ' ' + (cur || 'RWF'); }

    /* ---------------- Quantity steppers ---------------- */
    function bindQty(root, onChange) {
        $$('.qty', root).forEach(function (q) {
            var input = $('input', q);
            $$('button', q).forEach(function (b) {
                b.addEventListener('click', function () {
                    var v = parseInt(input.value, 10) || 1;
                    var max = parseInt(input.getAttribute('max'), 10) || 999;
                    v = b.getAttribute('data-step') === '+' ? Math.min(max, v + 1) : Math.max(1, v - 1);
                    input.value = v;
                    if (onChange) onChange();
                });
            });
            input.addEventListener('input', function () { if (onChange) onChange(); });
        });
    }

    /* ---------------- Event page: choose category + quantity, live total ---------------- */
    function initTicketPicker() {
        var form = $('[data-ticket-picker]');
        if (!form) return;
        var qty = $('input[name=quantity]', form);
        var totalEl = $('[data-total]', form);
        var submit = $('[data-book-btn]', form);
        var cur = form.getAttribute('data-currency');
        var maxPer = parseInt(form.getAttribute('data-max'), 10) || 10;

        function update() {
            var sel = $('input[name=categoryId]:checked', form);
            if (!sel) { totalEl.textContent = '—'; submit.disabled = true; return; }
            var price = parseFloat(sel.getAttribute('data-price'));
            var left = parseInt(sel.getAttribute('data-left'), 10);
            var max = Math.min(left, maxPer);
            qty.setAttribute('max', max);
            var v = Math.min(Math.max(1, parseInt(qty.value, 10) || 1), max);
            qty.value = v;
            totalEl.textContent = money(price * v, cur);
            submit.disabled = max < 1;
        }
        $$('input[name=categoryId]', form).forEach(function (r) { r.addEventListener('change', update); });
        bindQty(form, update);
        update();
    }

    /* ---------------- Staff-assisted booking: event -> category -> total ---------------- */
    function initStaffBooking() {
        var form = $('[data-staff-booking]');
        if (!form) return;
        var data = JSON.parse(form.getAttribute('data-events') || '[]');
        var cur = form.getAttribute('data-currency');
        var ev = $('[name=EventId]', form);
        var cat = $('[name=TicketCategoryId]', form);
        var qty = $('[name=Quantity]', form);
        var info = $('[data-cat-info]', form);
        var total = $('[data-total]', form);
        var customerSearch = $('[data-customer-search]', form);
        var customer = $('[name=CustomerId]', form);

        function fillCategories(keep) {
            var e = data.filter(function (x) { return String(x.id) === ev.value; })[0];
            var current = keep ? cat.getAttribute('data-value') : '';
            cat.innerHTML = '<option value="">' + (e ? 'Choose a category' : 'Choose an event first') + '</option>' +
                (e ? e.categories.map(function (c) {
                    return '<option value="' + c.id + '"' + (String(c.id) === current ? ' selected' : '') + (c.left < 1 ? ' disabled' : '') + '>' +
                        escapeHtml(c.name) + ' — ' + money(c.price, cur) + ' (' + (c.left < 1 ? 'sold out' : c.left + ' left') + ')</option>';
                }).join('') : '');
            cat.disabled = !e;
            update();
        }
        function update() {
            var e = data.filter(function (x) { return String(x.id) === ev.value; })[0];
            var c = e ? e.categories.filter(function (x) { return String(x.id) === cat.value; })[0] : null;
            var q = Math.max(1, parseInt(qty.value, 10) || 1);
            if (c) {
                qty.setAttribute('max', c.left);
                info.textContent = c.left + ' ticket(s) left in ' + c.name + ' · ' + money(c.price, cur) + ' each';
                total.textContent = money(c.price * q, cur);
            } else {
                info.textContent = '';
                total.textContent = '—';
            }
        }
        ev.addEventListener('change', function () { fillCategories(false); });
        cat.addEventListener('change', update);
        bindQty(form, update);
        fillCategories(true);

        if (customerSearch && customer) {
            customerSearch.addEventListener('input', function () {
                var t = customerSearch.value.trim().toLowerCase();
                var firstMatch = null;
                $$('option', customer).forEach(function (o) {
                    if (!o.value) return;
                    var ok = !t || o.textContent.toLowerCase().indexOf(t) >= 0;
                    o.hidden = !ok;
                    if (ok && !firstMatch) firstMatch = o;
                });
                if (t && firstMatch && (customer.selectedOptions[0] || {}).hidden !== false) customer.value = firstMatch.value;
            });
        }

        var paidRadios = $$('[name=PaymentStatus]', form);
        var payFields = $('[data-pay-fields]', form);
        function togglePay() {
            var paid = paidRadios.some(function (r) { return r.checked && r.value === 'paid'; });
            if (payFields) payFields.hidden = !paid;
        }
        paidRadios.forEach(function (r) { r.addEventListener('change', togglePay); });
        togglePay();
    }

    /* ---------------- Event form: add / remove ticket category rows ---------------- */
    function initCategoryRows() {
        var table = $('[data-category-rows]');
        if (!table) return;
        var body = $('tbody', table);
        var tpl = $('#categoryRowTemplate');
        var capacity = $('[name=Capacity]');
        var sumEl = $('[data-allocated]');

        function renumber() {
            $$('tr[data-cat-row]', body).forEach(function (tr, i) {
                $$('input', tr).forEach(function (inp) {
                    inp.name = inp.name.replace(/Categories\[\d+\]/, 'Categories[' + i + ']');
                });
            });
            sum();
        }
        function sum() {
            var total = 0;
            $$('input[name$=".Quantity"]', body).forEach(function (q) { total += parseInt(q.value, 10) || 0; });
            var cap = parseInt(capacity && capacity.value, 10) || 0;
            if (sumEl) {
                sumEl.textContent = total.toLocaleString('en-US') + ' / ' + (cap ? cap.toLocaleString('en-US') : '—');
                sumEl.closest('.alloc').classList.toggle('over', cap > 0 && total > cap);
            }
        }
        var add = $('[data-add-category]');
        if (add) add.addEventListener('click', function () {
            var row = tpl.content.firstElementChild.cloneNode(true);
            body.appendChild(row);
            renumber();
            icons();
            $('input', row).focus();
        });
        body.addEventListener('click', function (e) {
            var rm = e.target.closest('[data-remove-category]');
            if (!rm) return;
            rm.closest('tr').remove();
            renumber();
        });
        body.addEventListener('input', sum);
        if (capacity) capacity.addEventListener('input', sum);
        sum();
    }

    /* ---------------- Start ---------------- */
    document.addEventListener('DOMContentLoaded', function () {
        icons();
        initSidebar();
        initUserMenu();
        initModals();
        initCountUp();
        initTables();
        initCollapsibles();
        initForms();
        initSlides();
        initDirtyForms();
        initSwatches();
        initPublicNav();
        initTicketPicker();
        initStaffBooking();
        initCategoryRows();

        var box = $('#toasts');
        if (box) {
            toast(box.getAttribute('data-success'));
            toast(box.getAttribute('data-error'), true);
        }
    });
})();

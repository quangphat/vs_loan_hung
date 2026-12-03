(function ($) {
    'use strict';
    $(function () {
        var body = document.body;
        if (!body.classList.contains('crm-app')) return;
        var sidebar = document.getElementById('sidebar');
        var menuToggle = document.getElementById('crm-menu-toggle');
        var collapse = document.getElementById('crm-sidebar-collapse');
        var menuBackdrop = document.getElementById('crm-sidebar-backdrop');
        var panel = document.getElementById('appearance-panel');
        var backdrop = document.getElementById('appearance-backdrop');
        var form = document.getElementById('appearance-form');
        var colorText = document.getElementById('appearance-color-text');
        var colorPicker = document.getElementById('appearance-color-picker');
        var backgroundToggle = document.getElementById('appearance-use-background');
        var backgroundText = document.getElementById('appearance-background-text');
        var backgroundPicker = document.getElementById('appearance-background-picker');
        var backgroundControls = document.getElementById('appearance-background-controls');
        var saveButton = document.getElementById('appearance-save');
        var error = document.getElementById('appearance-error');
        var toast = document.getElementById('crm-toast');
        var viewport = window.matchMedia('(max-width: 991px)');
        var saved = { AccentColor: body.getAttribute('data-accent-color'), ColorMode: body.getAttribute('data-color-mode'), BackgroundColor: body.getAttribute('data-background-color') || '' };
        var saving = false, lastTrigger = null, toastTimer = null;

        function valid(settings) {
            return settings && /^#[0-9a-f]{6}$/i.test(settings.AccentColor) && ['light', 'dark', 'system'].indexOf(settings.ColorMode) >= 0 && (!settings.BackgroundColor || /^#[0-9a-f]{6}$/i.test(settings.BackgroundColor));
        }
        function channel(value) { value /= 255; return value <= .04045 ? value / 12.92 : Math.pow((value + .055) / 1.055, 2.4); }
        function hex(value) { return ('0' + Math.floor(value * .85).toString(16)).slice(-2); }
        function contrastInk(color) {
            var luminance = channel(parseInt(color.substr(1, 2), 16)) * .2126 + channel(parseInt(color.substr(3, 2), 16)) * .7152 + channel(parseInt(color.substr(5, 2), 16)) * .0722;
            return (luminance + .05) / .05 >= 1.05 / (luminance + .05) ? '#000000' : '#ffffff';
        }
        function syncBackgroundControls() {
            var enabled = backgroundToggle.checked;
            backgroundControls.hidden = !enabled;
            backgroundText.disabled = !enabled; backgroundText.required = enabled; backgroundPicker.disabled = !enabled;
        }
        function preview(settings) {
            if (!valid(settings)) return;
            var color = settings.AccentColor.toLowerCase();
            var r = parseInt(color.substr(1, 2), 16), g = parseInt(color.substr(3, 2), 16), b = parseInt(color.substr(5, 2), 16);
            var luminance = channel(r) * .2126 + channel(g) * .7152 + channel(b) * .0722;
            var foreground = (luminance + .05) / .05 >= 1.05 / (luminance + .05) ? '#000000' : '#ffffff';
            body.style.setProperty('--crm-accent', color);
            body.style.setProperty('--crm-accent-hover', '#' + hex(r) + hex(g) + hex(b));
            body.style.setProperty('--crm-accent-rgb', [r, g, b].join(','));
            body.style.setProperty('--crm-accent-ink', foreground);
            body.setAttribute('data-color-mode', settings.ColorMode);
            var background = (settings.BackgroundColor || '').toLowerCase();
            body.style.removeProperty('--crm-bg'); body.style.removeProperty('--crm-page-ink'); body.style.removeProperty('--crm-page-muted');
            if (background) {
                body.style.setProperty('--crm-bg', background);
                body.style.setProperty('--crm-page-ink', contrastInk(background));
                body.style.setProperty('--crm-page-muted', contrastInk(background));
            }
            backgroundToggle.checked = !!background;
            backgroundText.value = background;
            backgroundPicker.value = background || window.getComputedStyle(body).getPropertyValue('--crm-bg').trim();
            syncBackgroundControls();
            $(form).find('[data-background]').each(function () { this.setAttribute('aria-pressed', this.getAttribute('data-background') === background ? 'true' : 'false'); });
            $(form).find('[data-accent]').each(function () { this.setAttribute('aria-pressed', this.getAttribute('data-accent') === color ? 'true' : 'false'); });
            colorText.value = color; colorPicker.value = color;
            $(form).find('[name="ColorMode"]').each(function () { this.checked = this.value === settings.ColorMode; });
        }
        function selected() { return { AccentColor: colorText.value, ColorMode: $(form).find('[name="ColorMode"]:checked').val(), BackgroundColor: backgroundToggle.checked ? backgroundText.value : '' }; }
        function syncScroll() { body.style.overflow = !panel.hidden || body.classList.contains('sidebar-open') ? 'hidden' : ''; }
        window.crmNotify = function (message, failed) {
            window.clearTimeout(toastTimer);
            $(toast).text(message).toggleClass('is-error', !!failed); toast.hidden = false;
            toastTimer = window.setTimeout(function () { toast.hidden = true; }, 4500);
        };
        function setCollapsed(collapsed) {
            body.classList.toggle('sidebar-collapsed', collapsed && !viewport.matches);
            collapse.setAttribute('aria-expanded', collapsed ? 'false' : 'true');
            collapse.setAttribute('aria-label', collapsed ? 'Mở rộng menu' : 'Thu gọn menu');
            if (!viewport.matches) menuToggle.setAttribute('aria-expanded', collapsed ? 'false' : 'true');
        }
        function closeMenu() { body.classList.remove('sidebar-open'); menuBackdrop.hidden = true; if (viewport.matches) menuToggle.setAttribute('aria-expanded', 'false'); syncScroll(); }
        function restoreSidebar() {
            setCollapsed(false); closeMenu();
        }
        $(menuToggle).on('click', function () {
            if (!viewport.matches) setCollapsed(!body.classList.contains('sidebar-collapsed'));
            else { var opened = body.classList.toggle('sidebar-open'); menuBackdrop.hidden = !opened; menuToggle.setAttribute('aria-expanded', opened ? 'true' : 'false'); syncScroll(); }
        });
        $(collapse).on('click', function () { setCollapsed(!body.classList.contains('sidebar-collapsed')); });
        $(menuBackdrop).on('click', closeMenu);
        $(sidebar).on('click', 'a', function (event) {
            if (body.classList.contains('sidebar-collapsed') && this.classList.contains('dropdown-toggle')) {
                event.preventDefault(); event.stopImmediatePropagation(); setCollapsed(false); $(this).parent().addClass('open');
            } else if (viewport.matches && this.getAttribute('href') !== '#') closeMenu();
        });
        if (viewport.addEventListener) viewport.addEventListener('change', restoreSidebar);
        else viewport.addListener(restoreSidebar);
        restoreSidebar();

        // Exact path matching is a fallback for legacy views without a valid menu index.
        var path = window.location.pathname.replace(/\/$/, '').toLowerCase();
        $(sidebar).find('a[href]').each(function () {
            if (this.getAttribute('href') === '#' || this.getAttribute('target') === '_blank' || this.origin !== window.location.origin) return;
            if (this.pathname.replace(/\/$/, '').toLowerCase() === path) {
                $(sidebar).find('li').removeClass('active open');
                $(sidebar).find('[aria-current]').removeAttr('aria-current');
                $(this).attr('aria-current', 'page').parents('li').addClass('active open');
            }
        });

        function openPanel(trigger) {
            lastTrigger = trigger; closeMenu(); preview(saved); error.hidden = true;
            panel.hidden = false; backdrop.hidden = false;
            $('[data-appearance-open]').attr('aria-expanded', 'true');
            syncScroll(); panel.focus();
        }
        function closePanel() {
            if (!saving) preview(saved);
            panel.hidden = true; backdrop.hidden = true;
            $('[data-appearance-open]').attr('aria-expanded', 'false'); syncScroll();
            var target = lastTrigger && lastTrigger.offsetParent !== null ? lastTrigger : menuToggle;
            target.focus();
        }
        $('[data-appearance-open]').on('click', function (event) { event.preventDefault(); openPanel(this); });
        $('[data-appearance-close]').on('click', closePanel); $(backdrop).on('click', closePanel);
        $(document).on('keydown.crmShell', function (event) {
            if (event.key === 'Escape' || event.keyCode === 27) {
                if (!panel.hidden) { event.preventDefault(); closePanel(); }
                else if (body.classList.contains('sidebar-open')) { closeMenu(); menuToggle.focus(); }
            }
            if ((event.key === 'Tab' || event.keyCode === 9) && !panel.hidden) {
                var controls = $(panel).find('button:not(:disabled),input:not(:disabled),a[href],[tabindex="0"]').filter(':visible').toArray();
                if (!controls.length) return;
                var first = controls[0], last = controls[controls.length - 1];
                if (event.shiftKey && (document.activeElement === first || document.activeElement === panel)) { event.preventDefault(); last.focus(); }
                else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
            }
        });
        $(form).find('[data-accent]').on('click', function () { var settings = selected(); settings.AccentColor = this.getAttribute('data-accent'); preview(settings); });
        $(colorPicker).on('input change', function () { var settings = selected(); settings.AccentColor = this.value; preview(settings); });
        $(colorText).on('input change', function () { var settings = selected(); if (valid(settings)) preview(settings); });
        $(form).find('[name="ColorMode"]').on('change', function () { preview(selected()); });
        $(backgroundToggle).on('change', function () { if (this.checked && !backgroundText.value) backgroundText.value = backgroundPicker.value; preview(selected()); });
        $(form).find('[data-background]').on('click', function () { var settings = selected(); settings.BackgroundColor = this.getAttribute('data-background'); preview(settings); });
        $(backgroundPicker).on('input change', function () { var settings = selected(); settings.BackgroundColor = this.value; preview(settings); });
        $(backgroundText).on('input change', function () { var settings = selected(); if (/^#[0-9a-f]{6}$/i.test(this.value) && valid(settings)) preview(settings); });
        $('#appearance-reset').on('click', function () { preview({ AccentColor: '#176b55', ColorMode: 'light', BackgroundColor: '' }); });
        $(form).on('submit', function (event) {
            event.preventDefault(); if (saving || !form.checkValidity() || !valid(selected())) return;
            var payload = $(form).serialize(), label = $(saveButton).text();
            saving = true; error.hidden = true;
            $(form).find('input,button:not([data-appearance-close])').prop('disabled', true);
            $(saveButton).text('Đang lưu...');
            $.ajax({
                type: 'POST', dataType: 'json', url: form.action, data: payload, timeout: 20000,
                success: function (response) {
                    if (response && response.success === true && valid(response.settings)) {
                        saved = { AccentColor: response.settings.AccentColor, ColorMode: response.settings.ColorMode, BackgroundColor: response.settings.BackgroundColor || '' };
                        preview(saved); body.setAttribute('data-accent-color', saved.AccentColor);
                        body.setAttribute('data-background-color', saved.BackgroundColor);
                        saving = false; closePanel(); window.crmNotify('Đã lưu giao diện cho tài khoản của bạn.');
                    } else { $(error).text('Chưa lưu được giao diện. Vui lòng thử lại.'); error.hidden = false; }
                },
                error: function (xhr) {
                    var message = xhr.status === 401 || xhr.status === 403 ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.' : 'Chưa lưu được giao diện. Vui lòng thử lại.';
                    if (xhr.responseJSON && typeof xhr.responseJSON.message === 'string') message = xhr.responseJSON.message;
                    $(error).text(message); error.hidden = false;
                    if (panel.hidden) { preview(saved); window.crmNotify(message, true); }
                },
                complete: function () { saving = false; $(form).find('input,button').prop('disabled', false); syncBackgroundControls(); $(saveButton).text(label); }
            });
        });
        preview(saved);
    });
})(jQuery);

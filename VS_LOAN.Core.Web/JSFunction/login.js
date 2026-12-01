(function ($) {
    'use strict';

    $(function () {
        var form = document.getElementById('form_login');
        if (!form) return;

        var userName = document.getElementById('userName');
        var password = document.getElementById('password');
        var remember = document.getElementById('rememberMe');
        var button = document.getElementById('btn_login');
        var toggle = document.getElementById('toggle_password');
        var alert = document.getElementById('login_alert');
        var capsHint = document.getElementById('password_caps');
        var buttonLabel = $(button).find('.login-submit-label');
        var defaultLabel = buttonLabel.text();
        var pending = false;
        var navigating = false;
        var fields = [userName, password];

        function fieldError(field, message) {
            field.setAttribute('aria-invalid', message ? 'true' : 'false');
            $(form).find('[data-valmsg-for="' + field.name + '"]').text(message || '');
        }

        function hideAlert() {
            alert.hidden = true;
            $(alert).find('[data-login-error]').text('');
        }

        function showAlert(message) {
            $(alert).find('[data-login-error]').text(message);
            alert.hidden = false;
            alert.focus();
        }

        function setBusy(busy) {
            pending = busy;
            form.setAttribute('aria-busy', busy ? 'true' : 'false');
            button.disabled = busy;
            remember.disabled = busy;
            toggle.disabled = busy;
            userName.readOnly = busy;
            password.readOnly = busy;
            $(button).toggleClass('is-loading', busy);
            buttonLabel.text(busy ? 'Đang đăng nhập...' : defaultLabel);
        }

        function validateFields() {
            var firstInvalid = null;
            fields.forEach(function (field) {
                var empty = field === userName ? !$.trim(field.value) : !field.value;
                fieldError(field, empty ? field.getAttribute('data-val-required') : '');
                if (empty && !firstInvalid) firstInvalid = field;
            });
            if (firstInvalid) firstInvalid.focus();
            return !firstInvalid;
        }

        fields.forEach(function (field) {
            $(field).on('input', function () {
                fieldError(field, '');
                hideAlert();
            });
        });

        toggle.hidden = false;
        $(toggle).on('click', function () {
            var reveal = password.type === 'password';
            password.type = reveal ? 'text' : 'password';
            toggle.setAttribute('aria-pressed', reveal ? 'true' : 'false');
            toggle.setAttribute('aria-label', reveal ? 'Ẩn mật khẩu' : 'Hiện mật khẩu');
            toggle.title = reveal ? 'Ẩn mật khẩu' : 'Hiện mật khẩu';
        });

        $(password).on('keydown keyup', function (event) {
            var keyboard = event.originalEvent;
            capsHint.hidden = !(keyboard && keyboard.getModifierState && keyboard.getModifierState('CapsLock'));
        }).on('blur', function () { capsHint.hidden = true; });

        $(form).on('submit', function (event) {
            event.preventDefault();
            if (pending || navigating) return;
            hideAlert();
            if (!validateFields()) return;

            // Capture the checkbox before disabling controls, preserving the existing endpoint contract.
            var payload = $(form).serialize();
            setBusy(true);
            $.ajax({
                type: 'POST',
                dataType: 'json',
                url: form.action,
                data: payload,
                timeout: 30000,
                success: function (data) {
                    if (data && data.success === true && typeof data.data === 'string' && data.data) {
                        navigating = true;
                        window.location.assign(data.data);
                        return;
                    }
                    var message = 'Không thể đăng nhập. Vui lòng kiểm tra lại thông tin.';
                    if (data && typeof data.data === 'string' && data.data) message = data.data;
                    else if (data && typeof data.code === 'string' && data.code) message = data.code;
                    showAlert(message);
                },
                error: function (xhr, status) {
                    showAlert(status === 'timeout'
                        ? 'Kết nối quá thời gian chờ. Vui lòng thử lại.'
                        : 'Không thể kết nối tới hệ thống. Vui lòng thử lại sau.');
                },
                complete: function () {
                    if (!navigating) setBusy(false);
                }
            });
        });

        $(window).on('pageshow', function (event) {
            if (event.originalEvent && event.originalEvent.persisted) {
                navigating = false;
                setBusy(false);
            }
        });

        // Avoid stealing focus from a browser-restored page or a control already selected by the user.
        if (!document.activeElement || document.activeElement === document.body) {
            (userName.value ? password : userName).focus();
        }
    });
})(jQuery);

// A little JavaScript. Everything here is a convenience: the site works without it.

// On an Edit form, a field that was ALREADY empty when the page opened is not checked in the
// browser. Older students can have gaps (no last name, say) and the person must still be able to
// fix something else. The server applies the same rule (see StudentsController.Edit).
// This runs immediately, before the validation scripts read the form.
document.querySelectorAll('form[data-relax-untouched]').forEach((form) => {
    form.querySelectorAll('[data-val="true"]').forEach((field) => {
        const empty = field.type === 'radio'
            ? !form.querySelector(`input[type="radio"][name="${field.name}"]:checked`)
            : field.value === '';
        if (empty) field.removeAttribute('data-val');
    });
});

document.addEventListener('DOMContentLoaded', () => {
    // Press "/" anywhere to jump to the search box.
    const search = document.getElementById('search');
    if (search) {
        document.addEventListener('keydown', (event) => {
            const typing = ['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement?.tagName);
            if (event.key === '/' && !typing && !event.ctrlKey && !event.metaKey) {
                event.preventDefault();
                search.focus();
                search.select();
            }
        });
    }

    // Clicking anywhere on a table row opens that student (the name is still a real link).
    document.querySelectorAll('tr[data-href]').forEach((row) => {
        row.addEventListener('click', (event) => {
            if (event.target.closest('a, button, input, select')) return;
            window.location.href = row.dataset.href;
        });
    });

    // A dropdown with data-autosubmit sends its form as soon as the value changes.
    document.querySelectorAll('select[data-autosubmit]').forEach((select) => {
        select.addEventListener('change', () => select.form?.submit());
    });
});
// Kopiert Text in die Zwischenablage. navigator.clipboard gibt es nur über HTTPS oder localhost, im Heimnetz über
// http:// hilft der ältere Weg über ein unsichtbares Textfeld.
window.mediaTaqqer = {
    copyText: async text => {
        if (navigator.clipboard) {
            await navigator.clipboard.writeText(text);
            return true;
        }

        const field = document.createElement('textarea');
        field.value = text;
        field.style.position = 'fixed';
        field.style.opacity = '0';
        document.body.appendChild(field);
        field.select();
        try {
            return document.execCommand('copy');
        } finally {
            field.remove();
        }
    }
};

"use strict";
var BlazorComponents;
(function (components) {
    const scriptless = /^(?:application\/(?:json|msword|octet-stream|pdf|vnd\.[\w.-]+|x-zip-compressed|zip)|text\/(?:csv|plain)|(?:audio|image|video)\/[\w.-]+)(?:; ?charset=[\w-]+)?$/;

    const forbidScripts = (target) => {
        const meta = target.createElement("meta");
        meta.httpEquiv = "Content-Security-Policy";
        meta.content = "script-src 'none'";
        target.head.append(meta);
    }

    const openWithoutScripts = (blob) => {
        const win = window.open();
        if (!win) {
            return;
        }
        const frame = document.createElement("iframe");
        frame.hidden = true;
        document.body.append(frame);
        forbidScripts(frame.contentDocument);
        forbidScripts(win.document);
        const link = win.document.createElement("a");
        link.href = frame.contentWindow.URL.createObjectURL(blob);
        link.click();
        setTimeout(() => frame.remove(), 60000);
    }

    components.setFocus = (id) => {
        const control = document.getElementById(id);
        if (control) {
            control.focus();
        }
    }

    components.saveAsFile = async (filename, contentType, stream) => {
        const buffer = await stream.arrayBuffer();
        const blob = new Blob([buffer], { type: contentType });
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.target = "_self";
        link.download = filename;
        link.click();
        link.remove();
        setTimeout(() => URL.revokeObjectURL(url), 0);
    }

    components.openNewWindow = async (contentType, stream) => {
        const buffer = await stream.arrayBuffer();
        const blob = new Blob([buffer], { type: contentType });
        if (!scriptless.test(blob.type)) {
            openWithoutScripts(blob);
            return;
        }
        const url = URL.createObjectURL(blob);
        const win = window.open(url);
        if (win) {
            setTimeout(() => URL.revokeObjectURL(url), 60000);
        } else {
            URL.revokeObjectURL(url);
        }
    }
})(BlazorComponents || (BlazorComponents = {}));

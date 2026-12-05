window.ticketDescriptionImages = (() => {
    const editors = new WeakMap();
    const supportedTypes = new Set(['image/png', 'image/jpeg', 'image/gif', 'image/webp']);
    let database;

    function openDatabase() {
        database ??= new Promise((resolve, reject) => {
            const request = indexedDB.open('kittyclaw-ticket-drafts', 1);
            request.onupgradeneeded = () => request.result.createObjectStore('images');
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
        return database;
    }

    async function readDraftFile(scope, id) {
        const db = await openDatabase();
        return new Promise((resolve, reject) => {
            const request = db.transaction('images').objectStore('images').get([scope, id]);
            request.onsuccess = () => resolve(request.result);
            request.onerror = () => reject(request.error);
        });
    }

    async function writeDraftFiles(write) {
        const db = await openDatabase();
        return new Promise((resolve, reject) => {
            const transaction = db.transaction('images', 'readwrite');
            transaction.oncomplete = resolve;
            transaction.onabort = () => reject(transaction.error);
            write(transaction.objectStore('images'));
        });
    }

    function newId() {
        return Array.from(crypto.getRandomValues(new Uint8Array(16)), value => value.toString(16).padStart(2, '0')).join('');
    }

    function draftScope(draftKey, create = false) {
        if (!draftKey) return null;
        try {
            const key = draftKey + ':image-scope';
            let scope = sessionStorage.getItem(key);
            if (!scope && create) {
                scope = newId();
                sessionStorage.setItem(key, scope);
            }
            return scope;
        } catch { return null; }
    }

    return {
        attach(textarea, draftKey, maximumBytes, rejectedMessage, draftStorageMessage) {
            if (!textarea || editors.has(textarea)) return;
            const editor = { files: new Map(), writes: new Set(), scope: draftScope(draftKey) };
            editors.set(textarea, editor);
            textarea.addEventListener('paste', event => {
                if (textarea.readOnly || textarea.disabled) return;
                const files = Array.from(event.clipboardData?.items ?? [])
                    .filter(item => item.kind === 'file' && item.type.startsWith('image/'))
                    .map(item => item.getAsFile()).filter(Boolean);
                if (!files.length) return;
                event.preventDefault();
                if (files.some(file => !supportedTypes.has(file.type) || !file.size || file.size > maximumBytes)) {
                    textarea.setCustomValidity(rejectedMessage);
                    textarea.reportValidity();
                    textarea.setCustomValidity('');
                    return;
                }

                editor.scope ??= draftScope(draftKey, true);
                const markdown = files.map(file => {
                    const id = newId();
                    editor.files.set(id, file);
                    if (editor.scope) {
                        const write = writeDraftFiles(store => store.put(file, [editor.scope, id]))
                            .catch(() => {
                                textarea.setCustomValidity(draftStorageMessage);
                                textarea.reportValidity();
                                textarea.setCustomValidity('');
                            }).finally(() => editor.writes.delete(write));
                        editor.writes.add(write);
                    }
                    return `![](kittyclaw-paste:${id})`;
                }).join('\n\n');

                // Native insertion keeps the caret and editor undo history.
                if (document.activeElement !== textarea || !document.execCommand('insertText', false, markdown)) {
                    textarea.setRangeText(markdown, textarea.selectionStart, textarea.selectionEnd, 'end');
                    textarea.dispatchEvent(new Event('input', { bubbles: true }));
                }
            });
        },

        async open(textarea, id) {
            const editor = editors.get(textarea);
            const file = editor?.files.get(id) ?? (editor?.scope ? await readDraftFile(editor.scope, id) : null);
            if (!file) throw new Error('The image is missing from the ticket draft.');
            // Blazor wraps the file when the caller requests IJSStreamReference.
            return file;
        },

        async clearDraft(textarea, draftKey) {
            const editor = editors.get(textarea);
            if (!editor?.scope) return;
            await Promise.all(editor.writes);
            const range = IDBKeyRange.bound([editor.scope, ''], [editor.scope, '\uffff']);
            await writeDraftFiles(store => store.delete(range));
            sessionStorage.removeItem(draftKey + ':image-scope');
        }
    };
})();

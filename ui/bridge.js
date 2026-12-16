const bridge = (() => {
            const pending = new Map();
            const listeners = {};
            let seq = 0;
            window.external.receiveMessage(json => {
                const msg = JSON.parse(json);
                if (msg.event) {
                    (listeners[msg.event] || []).forEach(cb => cb(msg.data));
                    return;
                }
                const p = pending.get(msg.id);
                if (!p) {
                    console.error('Unmatched IPC response', msg);
                    return;
                }
                pending.delete(msg.id);
                msg.ok ? p.resolve(msg.data) : p.reject(new Error(msg.error));
            });
            return {
                invoke(action, payload) {
                    return new Promise((resolve, reject) => {
                        const id = ++seq;
                        pending.set(id, { resolve, reject });
                        try {
                            window.external.sendMessage(JSON.stringify({ id, action, payload }));
                        } catch (e) {
                            pending.delete(id);
                            reject(e);
                        }
                    });
                },
                onEvent(name, cb) {
                    (listeners[name] ||= []).push(cb);
                }
            };
        })();

        
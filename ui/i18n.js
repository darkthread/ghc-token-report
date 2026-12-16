// Interface language for the shell, the report and the session viewer.
// Text is written in English in the source and looked up in a per-language table
// (English text -> translation), so anything not yet translated still shows in English.
// Tables are added by i18n.<lang>.js files; the report and viewer read the chosen
// language from the <html lang> attribute the shell writes into their templates.
const i18n = (() => {
    const languages = [['en', 'English'], ['zh-TW', '繁體中文']];
    const locales = {'en': 'en-US', 'zh-TW': 'zh-TW'};
    const tables = {};
    let lang = 'en';

    // Maps a BCP 47 tag to a supported language, or null.
    function match(tag) {
        tag = String(tag || '').toLowerCase();
        if (/^zh-(tw|hk|mo|hant)/.test(tag)) return 'zh-TW';
        if (tag === 'en' || tag.startsWith('en-')) return 'en';
        return null;
    }
    const fromSystem = tags => tags.map(match).find(Boolean) || 'en';
    function setLanguage(tag) { lang = match(tag) || 'en'; document.documentElement.lang = lang; }
    function add(language, entries) { Object.assign(tables[language] ??= {}, entries); }

    // t('{count} excluded', {count: 3}); placeholders work the same in every language.
    function t(text, vars = {}) {
        const translated = (lang !== 'en' && tables[lang]?.[text]) || text;
        return translated.replace(/\{(\w+)\}/g, (placeholder, name) => name in vars ? vars[name] : placeholder);
    }

    // Translates static markup: text nodes and title/placeholder/aria-label/alt attributes whose
    // whole (whitespace-normalized) text is in the table. An element with data-i18n-html="key" has
    // inline markup; its translation is stored under "html:key" and replaces its innerHTML.
    const attributes = ['title', 'placeholder', 'aria-label', 'alt'];
    const normalize = text => text.replace(/\s+/g, ' ').trim();
    function translateDom(root = document.body) {
        const table = tables[lang];
        if (lang === 'en' || !table) return;
        const visit = element => {
            for (const name of attributes) {
                const value = element.getAttribute(name);
                if (value && table[normalize(value)]) element.setAttribute(name, table[normalize(value)]);
            }
            const htmlKey = element.dataset.i18nHtml;
            if (htmlKey && table['html:' + htmlKey]) { element.innerHTML = table['html:' + htmlKey]; return; }
            for (const node of element.childNodes) {
                if (node.nodeType === Node.TEXT_NODE) {
                    const key = normalize(node.nodeValue);
                    if (key && table[key]) node.nodeValue = node.nodeValue.replace(node.nodeValue.trim(), table[key]);
                } else if (node.nodeType === Node.ELEMENT_NODE && node.tagName !== 'SCRIPT' && node.tagName !== 'STYLE') visit(node);
            }
        };
        visit(root);
    }

    const locale = () => locales[lang];
    // Dates and times use one fixed format in every language: yyyy-MM-dd HH:mm:ss (local time).
    const pad = n => String(n).padStart(2, '0');
    const time = value => { const d = new Date(value); return `${pad(d.getHours())}:${pad(d.getMinutes())}:${pad(d.getSeconds())}`; };
    const date = value => { const d = new Date(value); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`; };
    const dateTime = value => `${date(value)} ${time(value)}`;
    // ISO day strings (YYYY-MM-DD) are calendar days and already in the fixed format.
    const day = iso => String(iso).slice(0, 10);
    const dayRange = (from, to) => from === to ? day(from) : `${day(from)} – ${day(to)}`;

    setLanguage(document.documentElement.lang);
    return {
        languages, match, fromSystem, setLanguage, add, t, translateDom, time, date, dateTime, day, dayRange,
        get lang() { return lang; },
        get locale() { return locale(); },
    };
})();

const {t} = i18n;
// Labels are English source text; templates pass them through t() for the current language.
const tabs = [['overview','Overview'],['trends','Trends'],['value','Pricing efficiency'],['patterns','Work patterns'],['composition','Composition'],['detail','Task detail']];
const dateOptions = [['7','Last 7 days'],['14','Last 14 days'],['30','Last 30 days'],['90','Last 90 days'],['all','All time']];
const metricOptions = [['tokens','Tokens'],['cost','Cost']];
const appearances = [['light','Light'],['system','Match system'],['dark','Dark']];
const encode = text => String(text).replace(/[&<>"']/g, char => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[char]);
const json = value => JSON.stringify(value).replace(/</g,'\\u003c').replace(/>/g,'\\u003e').replace(/&/g,'\\u0026');
const preferences = new Map();
const reportStorage = {getItem(key){try{return localStorage.getItem(key)}catch{return preferences.get(key)??null}},setItem(key,value){preferences.set(key,value);try{localStorage.setItem(key,value)}catch{}}};
// The shell owns the date range and metric, so the report's own toolbar is hidden,
// as are section headings that would repeat the selected tab's name. The Filters button in the
// shell's tab bar shows and hides the filter sidebar, so the report's own toggle is hidden too.
const embeddedCss = `<style>
.hero,#usage-toolbar,#sidebar-toggle{display:none}
.layout.sidebar-collapsed .sidebar-shell{display:none}
.section[hidden]{display:none!important}
#dashboard-main>.section>.section-head:not(.trend-heading),#dashboard-main>.section>.trend-heading h2{display:none}
#dashboard-main>.section>.trend-heading{margin-top:0}
</style>`;
// Templates start with <html lang="en">; this writes the shell's language and theme in its place.
const htmlOpen = theme => `<html lang="${i18n.lang}" data-theme="${theme}">`;
function buildReport(template, result, theme){
    const values = {raw_json:json(result.rows),title_html:encode(t('Copilot Token Report')), 'datetime.now():%Y-%m-%d %H:%M':i18n.dateTime(result.generatedAt), 'str(has_tasks).lower()':'true',overview_secondary_card:'<div class="card"><div id="fig_effort" style="height:400px;"></div></div>',value_effort_card:'',provider_colors_json:json({'Anthropic':'#c96442','OpenAI':'#10a37f','Google':'#4285f4','xAI':'#000000','Other / Unknown':'#8c959f'})};
    for(const [kind,cls] of [['project','proj'],['model','model'],['provider','provider']]){
        const totals=new Map(); for(const row of result.rows) totals.set(row[kind],(totals.get(row[kind])||0)+row.total_tokens);
        const order=Array.from(totals.keys()).sort((left,right)=>totals.get(right)-totals.get(left));
        values[kind+'_order_json']=json(order); values['exclude_default_'+kind+'s_json']='[]';
        values[kind+'_checkbox_items']=order.map((name,index)=>`<div class="filter-item"><label class="proj-item"><input type="checkbox" class="${cls}-check" value="${encode(name)}" checked><span class="proj-name">${encode(name)}</span></label><button class="filter-only" onclick="selectOnly('${kind}',${index})">${encode(t('Only'))}</button><span class="filter-blocked" hidden>${encode(t('Excluded by provider'))}</span></div>`).join('');
        if(kind==='model')values.model_mix_colors_json=json(Object.fromEntries(order.slice().sort().map((name,index)=>[name,`hsl(${Math.round(index*137.508)%360},60%,44%)`])));
    }
    for(const key of ['project','model','provider','metric','datefilter','trend','sidebar'])values['storage_key_'+key+'_json']=json('report:'+key);
    return template.replaceAll('localStorage.', 'parent.reportPrefs.').replace('<html lang="en">',htmlOpen(theme)).replace('</head>',embeddedCss+'</head>').replace(/@@([^@]+)@@/g,(_,key)=>{if(!Object.hasOwn(values,key))throw Error('Missing template field: '+key);return values[key]});
}
window.reportPrefs=reportStorage;
const root = document.documentElement;
const systemScheme = matchMedia('(prefers-color-scheme: dark)');
const savedAppearance = root.dataset.appearance;
// Language: 'system' follows the Windows display language (written into data-system-language by the host).
const languageModes = ['system', ...i18n.languages.map(([code])=>code)];
const savedLanguage = languageModes.includes(root.dataset.language) ? root.dataset.language : 'system';
const systemLanguage = () => i18n.fromSystem([root.dataset.systemLanguage, ...navigator.languages].filter(Boolean));
const resolveLanguage = mode => mode==='system' ? systemLanguage() : mode;
i18n.setLanguage(resolveLanguage(savedLanguage));
document.title = t('Copilot Token Report');
// The last scan and report template, kept outside Vue's reactivity, to rebuild the report in another language.
let lastBuild = null;
let refreshTimer = null;
const app=Vue.createApp({
data:()=>({appearances,tabs,dateOptions,metricOptions,appearance:appearances.some(([mode])=>mode===savedAppearance)?savedAppearance:'system',systemDark:systemScheme.matches,pickerOpen:false,
    languageMode:savedLanguage,lang:i18n.lang,languageOpen:false,
    tab:'overview',busy:false,loaded:false,empty:false,generatedAt:null,error:'',output:'',report:{},session:null,sessionError:'',requestId:0}),
computed:{
    theme(){return this.appearance==='dark'||(this.appearance==='system'&&this.systemDark)?'dark':'light'},
    latestDay(){this.lang;return this.report.latestDate?i18n.day(this.report.latestDate):''},
    languageCode(){return this.lang==='zh-TW'?'中':'EN'},
    languageChoices(){
        const names=Object.fromEntries(i18n.languages);
        return [['system',this.t('Match system ({language})',{language:names[systemLanguage()]})],...i18n.languages];
    },
    status(){
        if(!this.generatedAt || this.empty || this.report.firstDate===undefined)return '';
        const time=i18n.time(this.generatedAt);
        return this.report.firstDate?this.t('{range}, updated {time}',{range:i18n.dayRange(this.report.firstDate,this.report.lastDate),time}):this.t('No matching usage, updated {time}',{time});
    },
},
watch:{theme(){this.applyTheme()},appearance(){this.saveAppearance()},languageMode(){this.applyLanguage()}},
methods:{
    // Reading this.lang makes every template that calls t() re-render when the language changes.
    t(text,vars){this.lang;return i18n.t(text,vars)},
    applyLanguage(){
        i18n.setLanguage(resolveLanguage(this.languageMode));
        this.lang=i18n.lang;
        document.title=t('Copilot Token Report');
        this.saveLanguage();
        if(lastBuild){this.report={};this.$refs.report.srcdoc=buildReport(lastBuild.template,lastBuild.result,this.theme)}
    },
    // Saves the choice and gives the window its translated title.
    saveLanguage(){bridge.invoke('language',{mode:this.languageMode,title:t('Copilot Token Report')}).catch(error=>console.warn('Language not saved',error))},
    applyTheme(){
        const theme=this.theme;
        document.documentElement.dataset.theme=theme;
        for(const frame of [this.$refs.report,this.$refs.viewer]){
            const root=frame?.contentDocument?.documentElement;
            if(root && root.dataset.theme!==theme){root.dataset.theme=theme;frame.contentWindow.applyTheme?.()}
        }
        this.saveAppearance();
    },
    // Saves the choice and matches the Windows title bar; repeated calls are harmless.
    saveAppearance(){bridge.invoke('appearance',{mode:this.appearance,dark:this.theme==='dark'}).catch(error=>console.warn('Appearance not saved',error))},
    async refresh(forceRefresh=true){
        if(this.busy)return;
        clearTimeout(refreshTimer);
        this.busy=true;this.error='';
        let refreshDelay=60000;
        try{
            const [result,template]=await Promise.all([bridge.invoke('scan',{forceRefresh:forceRefresh!==false}),bridge.invoke('template',{})]);
            this.report={};
            lastBuild={template,result};
            this.$refs.report.srcdoc=buildReport(template,result,this.theme);
            Object.assign(this,{loaded:true,empty:!result.rows.length,generatedAt:result.generatedAt,output:result.output});
            refreshDelay=Math.max(1000,Date.parse(result.expiresAt)-Date.now());
        }catch(error){this.error=error.message}
        finally{this.busy=false;refreshTimer=setTimeout(()=>this.refresh(false),refreshDelay)}
    },
    // Runs one of the report's global functions (setMetric, setDateFilter, resetFilters, toggleSidebar).
    callReport(name,...args){this.$refs.report?.contentWindow?.[name]?.(...args)},
    select(id){this.tab=id;this.$nextTick(()=>this.applyTab())},
    async openTaskSession({detail:id}){
        const dialog=this.$refs.dialog;
        if(this.busy || dialog.open)return;
        const request=++this.requestId;
        this.session=null;this.sessionError='';dialog.showModal();
        try{
            const [template,text]=await Promise.all([bridge.invoke('viewer',{}),bridge.invoke('session',{id})]);
            if(dialog.open && request===this.requestId)this.session={template:template.replace('<html lang="en">',htmlOpen(this.theme)),text};
        }catch(error){if(dialog.open && request===this.requestId)this.sessionError=error.message}
    },
    applyTab(){const frame=this.$refs.report, doc=frame?.contentDocument,main=doc?.querySelector('#dashboard-main');if(!main)return; doc.querySelector('#sec-overview').after(doc.querySelector('#sec-trends'));for(const section of main.querySelectorAll('.section'))section.hidden=section.id!=='sec-'+this.tab;frame.contentWindow.scrollTo(0,0);frame.contentWindow.dispatchEvent(new Event('resize'));},
    renderSession(event){
        if(!this.session || !this.$refs.dialog.open)return;
        try{
            const viewer=event.target.contentWindow, text=this.session.text;
            const data=viewer.__cv.parseAny(text);
            viewer.__cvRender.setRaw(text);
            viewer.__cvRender.render(data,null,false);
            viewer.__cvRender.setClose(()=>this.$refs.dialog.close());
        }catch(error){this.sessionError=error.message}
    }
},
mounted(){systemScheme.addEventListener('change',event=>{this.systemDark=event.matches});this.applyTheme();this.saveLanguage();this.refresh(false)},
beforeUnmount(){clearTimeout(refreshTimer)}});
const vm=app.mount('#app');

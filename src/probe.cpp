#include "ananke/probe.hpp"
#include "ananke/core.hpp"
#include <algorithm>
#include <charconv>
#include <cmath>
#include <iomanip>
#include <fstream>
#include <sstream>
#include <system_error>

namespace ananke {
namespace fs=std::filesystem;
Probe::Probe(fs::path root):root_(std::move(root)) {}
fs::path Probe::path(const std::string& rel) const { return root_/rel; }
std::optional<std::string> Probe::readText(const std::string& rel) const {
    std::ifstream in(path(rel),std::ios::binary);
    if(!in) return std::nullopt;
    std::string result; char c;
    while(result.size()<65536 && in.get(c)) result+=c;
    if(in.bad() || result.size()==65536) return std::nullopt;
    return trim(result);
}
std::optional<std::string> Probe::readBinary(const std::string& rel, std::size_t limit) const {
    std::ifstream in(path(rel),std::ios::binary);
    if(!in) return std::nullopt;
    std::string result(limit+1,'\0');
    in.read(result.data(),static_cast<std::streamsize>(result.size()));
    if(in.bad()) return std::nullopt;
    result.resize(static_cast<std::size_t>(in.gcount()));
    if(result.size()>limit) return std::nullopt;
    return result;
}
std::optional<HdrStaticMetadata> parseEdidHdr(const std::string& edid) {
    constexpr std::size_t block=128;
    if(edid.size()<2*block || edid.size()%block!=0) return std::nullopt;
    auto byte=[&](std::size_t i){ return static_cast<unsigned char>(edid[i]); };
    static constexpr unsigned char header[]={0x00,0xff,0xff,0xff,0xff,0xff,0xff,0x00};
    for(std::size_t i=0;i<8;++i) if(byte(i)!=header[i]) return std::nullopt;
    const std::size_t blocks=edid.size()/block;
    for(std::size_t b=0;b<blocks;++b) {
        unsigned sum=0;
        for(std::size_t i=0;i<block;++i) sum+=byte(b*block+i);
        if(sum%256!=0) return std::nullopt;
    }
    const std::size_t extensions=std::min<std::size_t>(byte(126),blocks-1);
    for(std::size_t b=1;b<=extensions;++b) {
        const std::size_t base=b*block;
        if(byte(base)!=0x02 || byte(base+1)<3) continue;
        const std::size_t end=byte(base+2);
        if(end==0) continue;
        if(end<4 || end>block-1) return std::nullopt;
        for(std::size_t i=4;i<end;) {
            const unsigned tag=byte(base+i)>>5, length=byte(base+i)&0x1f;
            if(i+1+length>end) return std::nullopt;
            if(tag==7 && length>=3 && byte(base+i+1)==6) {
                HdrStaticMetadata hdr;
                const unsigned eotf=byte(base+i+2);
                hdr.pq=(eotf&0x04)!=0; hdr.hlg=(eotf&0x08)!=0;
                // CTA-861.3: 50 * 2^(CV/32); minimum is relative to maximum.
                if(length>=4 && byte(base+i+4)) hdr.maxNits=50.0*std::pow(2.0,byte(base+i+4)/32.0);
                if(length>=5 && byte(base+i+5)) hdr.frameAverageNits=50.0*std::pow(2.0,byte(base+i+5)/32.0);
                if(length>=6 && hdr.maxNits) {
                    const double cv=byte(base+i+6)/255.0;
                    hdr.minNits=*hdr.maxNits*cv*cv/100.0;
                }
                return hdr;
            }
            i+=1+length;
        }
    }
    return std::nullopt;
}
std::vector<fs::path> Probe::entries(const std::string& rel) const {
    std::error_code ec; std::vector<fs::path> result;
    fs::directory_iterator end, it(path(rel), fs::directory_options::skip_permission_denied,ec);
    while(!ec && it!=end) { result.push_back(it->path().filename()); it.increment(ec); }
    std::sort(result.begin(),result.end()); return result;
}
static std::optional<long long> integer(const std::optional<std::string>& s) {
    if(!s) return {};
    long long v{};
    auto [end,ec]=std::from_chars(s->data(),s->data()+s->size(),v);
    if(ec!=std::errc{} || end!=s->data()+s->size()) return {};
    return v;
}
std::optional<ChargeModes> parseChargeTypes(const std::string& text) {
    ChargeModes modes;
    const std::vector<std::string> known={"Unknown","N/A","Trickle","Fast","Standard","Adaptive","Custom","Long_Life","Bypass"};
    std::istringstream input(text); std::string token;
    while(input>>token) {
        bool active=token.size()>2 && token.front()=='[' && token.back()==']';
        if(active) token=token.substr(1,token.size()-2);
        if(std::find(known.begin(),known.end(),token)==known.end() ||
           std::find(modes.choices.begin(),modes.choices.end(),token)!=modes.choices.end()) return {};
        modes.choices.push_back(token);
        if(active) {
            if(!modes.current.empty()) return {};
            modes.current=token;
        }
    }
    if(modes.current.empty()) return {};
    return modes;
}
Snapshot Probe::read() const {
    Snapshot s; s.mode=root_==fs::path("/") ? "live-read-only" : "offline-fixture";
    s.vendor=readText("sys/class/dmi/id/sys_vendor").value_or("");
    s.model=readText("sys/class/dmi/id/product_name").value_or("");
    s.bios=readText("sys/class/dmi/id/bios_version").value_or("");
    s.targetHardware=s.vendor=="LENOVO" && s.model=="83M0";
    s.system=readText("proc/sys/kernel/osrelease").value_or("Unavailable");
    // Prefer the Legion-specific handler. Multiple handlers must not be
    // conflated: the aggregate may return custom when handlers disagree.
    std::string profileBase;
    int handlers=0;
    for(const auto& e:entries("sys/class/platform-profile")) {
        auto b="sys/class/platform-profile/"+e.string()+"/";
        auto name=readText(b+"name").value_or("");
        if(name.find("lenovo")!=std::string::npos || name.find("ideapad")!=std::string::npos) {
            ++handlers; profileBase=b;
        }
    }
    if(handlers==1) {
        s.profile=readText(profileBase+"profile").value_or("");
        std::istringstream choices(readText(profileBase+"choices").value_or("")); std::string c;
        while(choices>>c) s.profileChoices.push_back(c);
    } else if(handlers==0) {
        s.profile=readText("sys/firmware/acpi/platform_profile").value_or("");
        std::istringstream choices(readText("sys/firmware/acpi/platform_profile_choices").value_or("")); std::string c;
        while(choices>>c) s.profileChoices.push_back(c);
    }
    s.capabilities.push_back({"profiles","Profili Lenovo",s.profile.empty()?"unavailable":"read-only",
        handlers>1?"Più gestori Lenovo: selezione del dispositivo da verificare":
        s.profile.empty()?"Interfaccia platform_profile non rilevata":"Lettura disponibile; scritture non abilitate nella build diagnostica"});
    std::vector<std::string> amdCards;
    for(const auto& e:entries("sys/bus/pci/devices")) {
        auto b="sys/bus/pci/devices/"+e.string()+"/";
        // PCI display class only: the GPU's audio function has its own power state.
        if(!readText(b+"class").value_or("").starts_with("0x03")) continue;
        const auto vendor = readText(b+"vendor");
        if(vendor=="0x10de") {
            s.readings.push_back({"NVIDIA runtime power",readText(b+"power/runtime_status").value_or("unknown"),"","sysfs"});
        }
        if(vendor=="0x1002") amdCards.push_back(b);
    }
    if(amdCards.size()==1) {
        const auto& base=amdCards.front();
        const auto runtime=readText(base+"power/runtime_status").value_or("unknown");
        s.readings.push_back({"Radeon runtime power",runtime,"","sysfs"});
        if(runtime=="active") {
            const auto load=integer(readText(base+"gpu_busy_percent"));
            if(load && *load>=0 && *load<=100)
                s.readings.push_back({"Radeon load",std::to_string(*load),"%","sysfs"});
            const auto used=integer(readText(base+"mem_info_vram_used"));
            const auto total=integer(readText(base+"mem_info_vram_total"));
            if(used && total && *used>=0 && *total>0 && *used<=*total) {
                constexpr auto mib=1024LL*1024;
                s.readings.push_back({"Radeon VRAM",std::to_string(*used/mib)+" / "+std::to_string(*total/mib),"MiB","sysfs"});
            }
            for(const auto& hwmon:entries(base+"hwmon")) {
                const auto sensors=base+"hwmon/"+hwmon.string()+"/";
                if(readText(sensors+"name")!="amdgpu" || readText(sensors+"freq1_label")!="sclk") continue;
                const auto hz=integer(readText(sensors+"freq1_input"));
                if(hz && *hz>=0)
                    s.readings.push_back({"Radeon clock",std::to_string(*hz/1000000),"MHz","sysfs"});
                break;
            }
        }
    }
    auto watts=[](long long micro) {
        std::ostringstream value;
        value.setf(std::ios::fixed);
        value.precision(1);
        value << static_cast<double>(micro) / 1000000.0;
        return value.str();
    };
    for(const auto& e:entries("sys/class/hwmon")) {
        auto b="sys/class/hwmon/"+e.string()+"/";
        auto name=readText(b+"name").value_or("");
        if(name.empty()) continue;
        // Sensor access on a sleeping dGPU can wake it. No NVML polling.
        const bool nvidia=name.starts_with("nvidia") || readText(b+"device/vendor")=="0x10de";
        if(nvidia) {
            if(readText(b+"device/power/runtime_status")!="active") continue;
        }
        if(name=="amdgpu" && readText(b+"device/power/runtime_status")=="suspended") continue;
        if((name=="amdgpu" && readText(b+"power1_label")=="PPT") || nvidia) {
            const auto power=integer(readText(b+"power1_average"));
            if(power && *power>=0 && *power<=1000000000)
                s.readings.push_back({nvidia?"NVIDIA power":"AMD SoC power",watts(*power),"W",b+"power1_average"});
        }
        if(name=="lenovo_wmi_other") {
            for(const auto& device:{"fan1", "fan2"}) {
                const auto attr=std::string(device)+"_target";
                const auto target=integer(readText(b+attr));
                if(target && *target>=0 && *target<=20000)
                    s.readings.push_back({name+" / "+attr,std::to_string(*target),"rpm","sysfs"});
            }
        }
        for(const auto& f:entries(b)) {
            auto filename=f.string(); bool temp=filename.starts_with("temp") && filename.ends_with("_input");
            bool fan=filename.starts_with("fan") && filename.ends_with("_input");
            if(!temp && !fan) continue;
            auto v=integer(readText(b+filename)); if(!v) continue;
            if(temp && (*v<0 || *v>125000)) continue;
            if(fan && (*v<0 || *v>20000)) continue;
            auto label=readText(b+filename.substr(0,filename.size()-6)+"_label").value_or(filename);
            std::ostringstream formatted;
            if(temp) { formatted.setf(std::ios::fixed); formatted.precision(1); formatted<<static_cast<double>(*v)/1000.0; }
            else formatted<<*v;
            s.readings.push_back({name+" / "+label,formatted.str(),temp?"°C":"rpm","sysfs"});
        }
    }
    bool externalSeen=false, externalUnknown=false, externalOnline=false;
    unsigned presentBatteries = 0;
    auto decimal=[](long long raw) {
        std::ostringstream out;
        out.setf(std::ios::fixed); out.precision(1); out<<static_cast<double>(raw)/1000000.0;
        return out.str();
    };
    for(const auto& e:entries("sys/class/power_supply")) {
        auto b="sys/class/power_supply/"+e.string()+"/";
        auto type=readText(b+"type").value_or("");
        if((type=="Mains" || type.starts_with("USB")) && readText(b+"scope")!="Device") {
            externalSeen=true;
            auto online=integer(readText(b+"online"));
            if(online && *online==1) externalOnline=true;
            else if(!online || *online!=0) externalUnknown=true;
        }
        if(type!="Battery" || readText(b+"present")=="0") continue;
        ++presentBatteries;
        if(auto modes=parseChargeTypes(readText(b+"charge_types").value_or(""))) {
            s.chargeModes = *modes;
            s.readings.push_back({"Modalità carica",modes->current,"",b+"charge_types"});
            if(modes->current=="Standard" || modes->current=="Fast" || modes->current=="Long_Life") {
                for(const auto& [choice,label]:std::vector<std::pair<std::string,std::string>>{
                    {"Long_Life","Conservazione batteria"},{"Fast","Carica rapida"}})
                    if(std::find(modes->choices.begin(),modes->choices.end(),choice)!=modes->choices.end())
                        s.readings.push_back({label,modes->current==choice?"on":"off","",b+"charge_types"});
            }
        }
        auto capacity=integer(readText(b+"capacity"));
        if(capacity && *capacity>=0 && *capacity<=100) s.readings.push_back({"Batteria",std::to_string(*capacity),"%","power_supply"});
        const auto status=readText(b+"status").value_or("unknown");
        s.readings.push_back({"Stato batteria",status,"","power_supply"});
        const auto power=integer(readText(b+"power_now"));
        if(power && *power>=0 && *power<=1000000000)
            s.readings.push_back({"Potenza batteria",watts(*power),"W",b+"power_now"});
        auto full=integer(readText(b+"energy_full")), design=integer(readText(b+"energy_full_design"));
        if(full && *full>0)
            s.readings.push_back({"Capacità piena",decimal(*full),"Wh","power_supply"});
        if(design && *design>0)
            s.readings.push_back({"Capacità nominale",decimal(*design),"Wh","power_supply"});
        auto cycles=integer(readText(b+"cycle_count"));
        if(cycles && *cycles>=0)
            s.readings.push_back({"Cicli batteria",std::to_string(*cycles),"","power_supply"});
        if(!full || !design) { full=integer(readText(b+"charge_full")); design=integer(readText(b+"charge_full_design")); }
        if(full && design && *design>0 && *full>0 && static_cast<double>(*full)/static_cast<double>(*design)<=2.0)
            s.readings.push_back({"Capacità rispetto al nominale",std::to_string(static_cast<int>(100.0 * static_cast<double>(*full) / static_cast<double>(*design))),"%","power_supply"});
    }
    if(presentBatteries!=1) s.chargeModes.reset();
    s.readings.push_back({"Alimentazione esterna",externalOnline?"online":externalSeen && !externalUnknown?"offline":"unknown","","power_supply"});
    // Prefer a single hardware interface over legacy firmware duplicates.
    // With multiple hardware interfaces, do not guess which display is internal.
    auto backlights=entries("sys/class/backlight");
    std::vector<fs::path> raw;
    for(const auto& e:backlights)
        if(readText("sys/class/backlight/"+e.string()+"/type")=="raw") raw.push_back(e);
    auto candidates=raw.empty()?backlights:raw;
    bool brightnessAvailable=false;
    if(candidates.size()==1) {
        auto b="sys/class/backlight/"+candidates.front().string()+"/";
        auto actual=integer(readText(b+"actual_brightness"));
        auto maximum=integer(readText(b+"max_brightness"));
        if(actual && maximum && *maximum>0 && *actual>=0 && *actual<=*maximum) {
            auto percent=static_cast<int>(100.0*static_cast<double>(*actual)/static_cast<double>(*maximum)+0.5);
            s.readings.push_back({"Luminosità display",std::to_string(percent),"%",b+"actual_brightness"});
            brightnessAvailable=true;
        }
    }
    s.capabilities.push_back({"brightness","Luminosità display",brightnessAvailable?"read-only":"unavailable",
        brightnessAvailable?"Livello hardware letto; modifiche gestite da KDE":
        candidates.size()>1?"Più interfacce display: selezione da verificare":"Livello hardware assente o non valido"});
    // HDR luminance declared by the internal panel, only when exactly one
    // eDP connector is connected and its EDID is valid.
    std::vector<std::string> panels;
    for(const auto& e:entries("sys/class/drm")) {
        const auto name=e.string();
        if(name.find("-eDP-")!=std::string::npos && readText("sys/class/drm/"+name+"/status")=="connected") panels.push_back(name);
    }
    if(panels.size()==1) {
        const auto edidPath="sys/class/drm/"+panels.front()+"/edid";
        if(auto edid=readBinary(edidPath,32768)) if(auto hdr=parseEdidHdr(*edid)) {
            auto nits=[](double value){
                std::ostringstream out; out.imbue(std::locale::classic());
                if(value<1) out<<std::fixed<<std::setprecision(4)<<value;
                else out<<static_cast<long long>(std::lround(value));
                return out.str();
            };
            if(hdr->maxNits) s.readings.push_back({"Panel peak luminance",nits(*hdr->maxNits),"nits",edidPath});
            if(hdr->frameAverageNits) s.readings.push_back({"Panel full-frame luminance",nits(*hdr->frameAverageNits),"nits",edidPath});
            if(hdr->minNits) s.readings.push_back({"Panel black luminance",nits(*hdr->minNits),"nits",edidPath});
            std::string transfer=hdr->pq?"PQ":"";
            if(hdr->hlg) transfer+=transfer.empty()?"HLG":" · HLG";
            if(!transfer.empty()) s.readings.push_back({"Panel HDR transfer",transfer,"",edidPath});
        }
    }
    std::vector<std::string> firmwareHandlers;
    if(s.targetHardware) for(const auto& e:entries("sys/class/firmware-attributes"))
        if(e.string()=="lenovo-wmi-other" || e.string().starts_with("lenovo-wmi-other-"))
            firmwareHandlers.push_back("sys/class/firmware-attributes/"+e.string()+"/attributes/");
    if(firmwareHandlers.size()==1) {
        for(const auto& [id,unit]:std::vector<std::pair<std::string,std::string>>{
            {"ppt_pl1_spl","W"},{"ppt_pl2_sppt","W"},{"cpu_temp","°C"},{"gpu_temp","°C"}}) {
            auto b=firmwareHandlers.front()+id+"/";
            auto lo=integer(readText(b+"min_value")), hi=integer(readText(b+"max_value"));
            auto step=integer(readText(b+"scalar_increment"));
            if(readText(b+"type")!="integer" || !lo || !hi || !step || *lo<0 || *hi<=*lo || *step<=0) continue;
            auto current=integer(readText(b+"current_value"));
            if(current && (*current<*lo || *current>*hi || (*current-*lo)%*step!=0)) current.reset();
            auto factory = integer(readText(b + "default_value"));
            if (factory && (*factory < *lo || *factory > *hi || (*factory - *lo) % *step != 0)) factory.reset();
            s.firmwareLimits.push_back({id,unit,b,*lo,*hi,*step,current,factory});
        }
    }
    if (firmwareHandlers.size() == 1) {
        for (const auto* id : {"gpu_nv_ctgp", "gpu_nv_ppab"}) {
            const auto base = firmwareHandlers.front() + id + '/';
            if (readText(base + "type") != "integer") continue;
            const auto value = integer(readText(base + "current_value"));
            if (value && *value >= 0 && *value <= 1000)
                s.readings.push_back({id, std::to_string(*value), "W", base + "current_value"});
        }
    }
    const bool hasCpuLimits = std::ranges::any_of(s.firmwareLimits, [](const auto& limit) { return limit.id != "gpu_temp"; });
    s.capabilities.push_back({"cpu-limits","Intervalli CPU",hasCpuLimits?"read-only":"unavailable",
        !hasCpuLimits?"Interfaccia Lenovo assente, ambigua o intervalli non validi":"Valori riportati dal driver nel profilo attuale; nessuna scrittura o verifica sotto carico"});
    s.capabilities.push_back({"telemetry","Sensori",s.readings.empty()?"unavailable":"read-only",
        s.readings.empty()?"Nessuna lettura disponibile":"Valori esposti dal kernel; nessuna interrogazione forzata della GPU"});
    for(const auto& [id,title]: std::vector<std::pair<std::string,std::string>>{
        {"fans","Curve ventole"},{"limits","Limiti CPU / GPU"},{"keyboard","Tastiera Spectrum"},
        {"charge","Conservazione e carica rapida"},{"display","Schermo e HDR"},{"colour","Calibrazione di fabbrica"},
        {"sound","Audio ed equalizzatore"},{"automation","Automazioni"},{"controller","Steam Controller 2026"}})
        s.capabilities.push_back({id,title,"pending","Da integrare e collaudare su Fedora; nessuna scrittura hardware abilitata"});
    return s;
}
std::string Snapshot::json() const {
    std::ostringstream o;
    o<<"{\"schemaVersion\":1,\"mode\":"<<jsonString(mode)<<",\"vendor\":"<<jsonString(vendor)
     <<",\"model\":"<<jsonString(model)<<",\"bios\":"<<jsonString(bios)<<",\"kernel\":"<<jsonString(system)
     <<",\"targetHardware\":"<<(targetHardware?"true":"false")<<",\"profile\":"<<jsonString(profile)<<",\"profileChoices\":[";
    bool first=true; for(const auto& p:profileChoices) { if(!first)o<<','; first=false; o<<jsonString(p); }
    o<<"],\"readings\":["; first=true;
    for(const auto& r:readings) { if(!first)o<<','; first=false;
        o<<"{\"name\":"<<jsonString(r.name)<<",\"value\":"<<jsonString(r.value)<<",\"unit\":"<<jsonString(r.unit)<<",\"source\":"<<jsonString(r.source)<<'}'; }
    o<<"],\"chargeModes\":";
    if(chargeModes) {
        o<<"{\"current\":"<<jsonString(chargeModes->current)<<",\"choices\":[";
        first=true;
        for(const auto& choice:chargeModes->choices) { if(!first)o<<','; first=false; o<<jsonString(choice); }
        o<<"]}";
    } else {
        o<<"null";
    }
    o<<",\"firmwareLimits\":["; first=true;
    for(const auto& f:firmwareLimits) { if(!first)o<<','; first=false;
        o<<"{\"id\":"<<jsonString(f.id)<<",\"unit\":"<<jsonString(f.unit)<<",\"source\":"<<jsonString(f.source)
         <<",\"minimum\":"<<f.minimum<<",\"maximum\":"<<f.maximum<<",\"step\":"<<f.step<<",\"current\":";
        if(f.current) o<<*f.current; else o<<"null";
        o << ",\"factory\":";
        if (f.factory) o << *f.factory; else o << "null";
        o<<'}';
    }
    o<<"],\"capabilities\":["; first=true;
    for(const auto& c:capabilities) { if(!first)o<<','; first=false;
        o<<"{\"id\":"<<jsonString(c.id)<<",\"title\":"<<jsonString(c.title)<<",\"status\":"<<jsonString(c.status)<<",\"reason\":"<<jsonString(c.reason)<<'}'; }
    o<<"]}"; return o.str();
}
Snapshot demoSnapshot() {
    Snapshot s; s.vendor="LENOVO"; s.model="83M0"; s.bios="DEMO"; s.mode="demo";
    s.system="Dati simulati — nessun accesso hardware"; s.profile="balanced";
    s.profileChoices={"low-power","balanced","performance","max-power","custom"};
    s.readings={{"CPU", "42.0","°C","demo"},{"Ventola CPU","1800","rpm","demo"},
        {"Ventola GPU","1800","rpm","demo"},{"Batteria","78","%","demo"},{"NVIDIA runtime power","suspended","","demo"},
        {"Panel peak luminance","1015","nits","demo"},{"Panel full-frame luminance","508","nits","demo"},
        {"Panel black luminance","0.0006","nits","demo"},{"Panel HDR transfer","PQ","","demo"}};
    s.capabilities=Probe(fs::path("__ananke_no_hardware__")).read().capabilities;
    return s;
}
}

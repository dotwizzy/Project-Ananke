#include "ananke/core.hpp"
#include <algorithm>
#include <charconv>
#include <cmath>
#include <iomanip>
#include <set>
#include <sstream>
#include <stdexcept>

namespace ananke {
int wire(Profile p) {
    switch (p) {
    case Profile::Quiet: return 1;
    case Profile::Balanced: return 2;
    case Profile::Performance: return 3;
    case Profile::Extreme: return 224;
    case Profile::Custom: return 255;
    }
    throw std::invalid_argument("Unknown profile");
}
std::optional<Profile> fromWire(int v) {
    for (auto p : {Profile::Quiet, Profile::Balanced, Profile::Performance, Profile::Extreme, Profile::Custom})
        if (wire(p) == v) return p;
    return std::nullopt;
}
std::string profileName(Profile p) {
    switch(p) {
    case Profile::Quiet: return "Quiet";
    case Profile::Balanced: return "Balanced";
    case Profile::Performance: return "Performance";
    case Profile::Extreme: return "Extreme";
    case Profile::Custom: return "Custom";
    }
    return "Unknown";
}
bool Limit::accepts(int v) const {
    if (!choices.empty()) return std::find(choices.begin(), choices.end(), v) != choices.end();
    return step > 0 && minimum <= maximum && v >= minimum && v <= maximum &&
        (static_cast<std::int64_t>(v) - minimum) % step == 0;
}
Validation validateCurve(std::span<const int> a, int ceiling) {
    constexpr std::array floor{1,1,1,1,1,1,1,1,3,5};
    if (a.size() != 10) return {false,"Exactly ten levels are required"};
    if (ceiling < 5 || ceiling > 10) return {false,"Hardware ceiling is missing or invalid"};
    if (a[0] > 2) return {false,"First level must be at most two"};
    for (std::size_t i=0; i<a.size(); ++i) {
        if (a[i] < floor[i] || a[i] > ceiling) return {false,"Outside the safety floor or hardware ceiling"};
        if (i && a[i] < a[i-1]) return {false,"Curve must not decrease"};
    }
    if (a.back() <= a.front()) return {false,"Flat curves are refused"};
    return {true,{}};
}
bool ThermalGuard::observe(std::optional<double> c, Profile p, Time now) {
    if (p != Profile::Custom) { hotSince_.reset(); lastTime_.reset(); fired_=false; return false; }
    bool invalidTime = lastTime_ && (now < *lastTime_ || now-*lastTime_ > std::chrono::seconds(3));
    lastTime_=now;
    if (invalidTime || !c || !std::isfinite(*c) || *c <= 0 || *c > 125) {
        hotSince_.reset(); if (fired_) return false; fired_=true; return true;
    }
    if (*c < 88) { hotSince_.reset(); fired_=false; return false; }
    if (*c < 96) { hotSince_.reset(); return false; }
    if (!hotSince_) hotSince_=now;
    if (!fired_ && now-*hotSince_ >= std::chrono::seconds(5)) { fired_=true; return true; }
    return false;
}
void ThermalGuard::recoveryFailed() { fired_=false; }
std::string trim(std::string v) {
    auto first=v.find_first_not_of(" \t\r\n");
    return first==std::string::npos ? "" : v.substr(first,v.find_last_not_of(" \t\r\n")-first+1);
}
static int number(std::string s) {
    s=trim(s.substr(0,s.find('#'))); int result{};
    auto [end,ec]=std::from_chars(s.data(),s.data()+s.size(),result);
    if(ec!=std::errc{} || end!=s.data()+s.size()) throw std::invalid_argument("Invalid integer: "+s);
    return result;
}
Validation validateLighting(const LightingProfile& p) {
    if(p.slot<1 || p.slot>6) return {false,"Slot must be between one and six"};
    if((p.effect<1 || p.effect>13) && p.effect!=255) return {false,"Unknown effect"};
    if(p.speed<0 || p.speed>3 || p.direction<1 || p.direction>4 || p.colourMode<0 || p.colourMode>2)
        return {false,"Invalid effect parameter"};
    if(p.colours.size()>64) return {false,"Too many colours"};
    for(auto c:p.colours) if(c>0xffffff) return {false,"Invalid RGB colour"};
    if(p.name.find_first_of("\r\n")!=std::string::npos) return {false,"Multiline profile name"};
    return {true,{}};
}
std::vector<LightingProfile> parseLighting(const std::string& text) {
    if(text.size()>1024*1024) throw std::invalid_argument("Lighting file too large");
    std::istringstream input(text); std::string line; std::vector<LightingProfile> out;
    bool version=false;
    while(std::getline(input,line)) {
        if(line.starts_with("\xef\xbb\xbf")) line.erase(0,3);
        line=trim(line); if(line.empty() || line[0]=='#') continue;
        if(line=="[profile]") {
            if(!version || out.size()>=6) throw std::invalid_argument("Missing version or too many profiles");
            out.emplace_back(); out.back().slot=static_cast<int>(out.size()); continue;
        }
        auto eq=line.find('='); if(eq==std::string::npos) throw std::invalid_argument("Invalid lighting line");
        auto key=trim(line.substr(0,eq)); auto v=trim(line.substr(eq+1));
        if(out.empty()) {
            if(key!="version" || version || number(v)!=1) throw std::invalid_argument("Unsupported lighting version");
            version=true; continue;
        }
        auto& p=out.back();
        if(key=="name") p.name=v;
        else if(key=="slot") p.slot=number(v);
        else if(key=="effect") p.effect=number(v);
        else if(key=="speed") p.speed=number(v);
        else if(key=="direction") p.direction=number(v);
        else if(key=="colourmode" || key=="colormode") p.colourMode=number(v);
        else if(key=="colours" || key=="colors") {
            std::replace(v.begin(),v.end(),',',' '); std::replace(v.begin(),v.end(),';',' ');
            std::istringstream colours(v); std::string c; p.colours.clear();
            while(colours>>c) {
                if(c.starts_with('#')) c.erase(0,1);
                std::uint32_t rgb{}; auto [end,ec]=std::from_chars(c.data(),c.data()+c.size(),rgb,16);
                if(c.size()!=6 || ec!=std::errc{} || end!=c.data()+c.size()) throw std::invalid_argument("Invalid RGB token");
                p.colours.push_back(rgb);
            }
        } else p.extra[key]=v;
    }
    if(!version || out.empty()) throw std::invalid_argument("Empty lighting file");
    std::set<int> slots;
    for(const auto& p:out) {
        auto validation=validateLighting(p);
        if(!validation.ok) throw std::invalid_argument(validation.reason);
        if(!slots.insert(p.slot).second) throw std::invalid_argument("Duplicate lighting slot");
    }
    return out;
}
std::string serializeLighting(const std::vector<LightingProfile>& profiles) {
    std::ostringstream out; out<<"# Project Ananke keyboard lighting\nversion = 1\n";
    for(const auto& p:profiles) {
        if(auto v=validateLighting(p); !v.ok) throw std::invalid_argument(v.reason);
        out<<"\n[profile]\nslot = "<<p.slot<<"\nname = "<<p.name<<"\neffect = "<<p.effect
           <<"\nspeed = "<<p.speed<<"\ndirection = "<<p.direction<<"\ncolourmode = "<<p.colourMode<<"\ncolours =";
        for(auto rgb:p.colours) out<<' '<<std::uppercase<<std::hex<<std::setw(6)<<std::setfill('0')<<rgb;
        out<<std::dec<<'\n';
        for(const auto& [k,v]:p.extra) {
            if(k.find_first_of("\r\n=")!=std::string::npos || v.find_first_of("\r\n")!=std::string::npos)
                throw std::invalid_argument("Invalid extension field");
            out<<k<<" = "<<v<<'\n';
        }
    }
    auto result=out.str(); (void)parseLighting(result); return result;
}
SpectrumReport spectrumQuery(std::uint8_t op,int slot) {
    if(op!=0xd1 && op!=0xca && op!=0xcd && op!=0xcc) throw std::invalid_argument("Not a read opcode");
    if(op==0xcc && (slot<1 || slot>6)) throw std::invalid_argument("Invalid effect slot");
    if(op!=0xcc && slot!=-1) throw std::invalid_argument("Unexpected query payload");
    SpectrumReport r{}; r[0]=7; r[1]=op; r[2]=0xc0; r[3]=3;
    if(slot>=0) r[4]=static_cast<std::uint8_t>(slot);
    return r;
}
bool matchesSpectrumReply(std::span<const std::uint8_t> r,std::uint8_t op,int slot) {
    if (r.size() < 5 || r.size() > SpectrumReport{}.size() || r[0] != 7 || r[1] != op) return false;
    // hidraw can return only the reply header and its declared payload.
    if (r.size() != SpectrumReport{}.size()) {
        const std::size_t payload = r[2] | (static_cast<std::size_t>(r[3]) << 8);
        if (payload == 0 || payload != r.size() - 4) return false;
    }
    if (op == 0xcc) return r.size() >= 7 && slot >= 1 && slot <= 6 && r[4] == slot;
    if(op==0xca) return r[4]>=1 && r[4]<=6;
    if(op==0xcd) return r[4]<=9;
    return op==0xd1;
}
std::string jsonString(const std::string& v) {
    std::ostringstream out; out<<'"';
    for(unsigned char c:v) {
        if(c=='"' || c=='\\') out<<'\\'<<c;
        else if(c<32) out<<"\\u"<<std::hex<<std::setw(4)<<std::setfill('0')<<static_cast<unsigned>(c)<<std::dec;
        else out<<c;
    }
    out<<'"'; return out.str();
}
} // namespace ananke

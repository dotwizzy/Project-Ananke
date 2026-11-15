#include "ananke/core.hpp"
#include "ananke/probe.hpp"
#include <cmath>
#include <fstream>
#include <iostream>
#include <limits>
#include <stdexcept>
#include <string>
#include <vector>
int count=0, failures=0;
void check(bool b,const char* name) { ++count; if(!b) { ++failures; std::cerr<<"FAIL "<<name<<'\n'; } }
std::string syntheticEdid(std::vector<unsigned char> blockData) {
    std::string base(128,'\0');
    const unsigned char header[]={0x00,0xff,0xff,0xff,0xff,0xff,0xff,0x00};
    for(int i=0;i<8;++i) base[i]=static_cast<char>(header[i]);
    base[18]=1; base[19]=4; base[126]=1;
    std::string cta(128,'\0'); cta[0]=2; cta[1]=3; cta[2]=static_cast<char>(4+blockData.size());
    for(std::size_t i=0;i<blockData.size();++i) cta[4+i]=static_cast<char>(blockData[i]);
    for(auto* b:{&base,&cta}) { unsigned sum=0; for(int i=0;i<127;++i) sum+=static_cast<unsigned char>((*b)[i]); (*b)[127]=static_cast<char>((256-sum%256)%256); }
    return base+cta;
}
template<typename F> void rejects(F f,const char* name) { try { f(); check(false,name); } catch(const std::exception&) { check(true,name); } }
int main(int argc,char** argv) {
    using namespace ananke;
    for(int v:{1,2,3,224,255}) check(fromWire(v) && wire(*fromWire(v))==v,"wire profile round trip");
    check(!fromWire(0) && !fromWire(4),"unknown wire values refused");
    check(Limit{0,0,0,{50,60,80,90,100}}.accepts(80),"discrete GPU power accepted");
    check(!Limit{0,0,0,{50,60,80,90,100}}.accepts(75),"non-discrete GPU power refused");
    check(!Limit{40,90,0,{}}.accepts(50),"missing range step refused");
    check(Limit{40,90,5,{}}.accepts(45) && !Limit{40,90,5,{}}.accepts(46),"range step enforced");
    std::array good{1,2,3,4,5,6,7,8,8,8};
    check(validateCurve(good,8).ok,"safe ramp accepted");
    check(!validateCurve(good,0).ok,"unknown hardware ceiling refused");
    auto bad=good; bad.fill(8); check(!validateCurve(bad,8).ok,"flat maximum ramp refused");
    bad=good; bad[4]=2; check(!validateCurve(bad,8).ok,"falling ramp refused");
    bad=good; bad[9]=10; check(!validateCurve(bad,8).ok,"firmware ceiling enforced");
    bad.fill(1); check(!validateCurve(bad,8).ok,"safety floor enforced");
    ThermalGuard g; auto t=ThermalGuard::Time{};
    for(int i=0;i<5;++i) check(!g.observe(96,Profile::Custom,t+std::chrono::seconds(i)),"five real seconds required");
    check(g.observe(96,Profile::Custom,t+std::chrono::seconds(5)),"hot interval requests recovery");
    check(!g.observe(98,Profile::Custom,t+std::chrono::seconds(6)),"latched recovery not repeated");
    g.recoveryFailed(); check(g.observe(98,Profile::Custom,t+std::chrono::seconds(7)),"failed recovery retried");
    check(!g.observe(80,Profile::Custom,t+std::chrono::seconds(8)),"cool sensor rearms guard");
    check(g.observe(std::nullopt,Profile::Custom,t+std::chrono::seconds(9)),"lost sensor requests stock recovery");
    ThermalGuard intermittent;
    check(!intermittent.observe(97,Profile::Custom,t),"initial hot sample");
    check(!intermittent.observe(90,Profile::Custom,t+std::chrono::seconds(2)),"cooler interval resets duration");
    check(!intermittent.observe(97,Profile::Custom,t+std::chrono::seconds(4)),"non-contiguous samples do not trigger");
    ThermalGuard stalled;
    stalled.observe(40,Profile::Custom,t);
    check(stalled.observe(40,Profile::Custom,t+std::chrono::seconds(10)),"sampling gap requests recovery");
    check(!stalled.observe(std::nullopt,Profile::Balanced,t),"stock mode doesn't change hardware");
    ThermalGuard invalid;
    check(invalid.observe(std::numeric_limits<double>::quiet_NaN(),Profile::Custom,t),"NaN is not safe");
    auto lighting=std::string("version=1\n[profile]\nslot=3\nname=Purple #1\neffect=11 # steady\ncolours=#A855F7 112233\ncolourmode=2\nfuture=value\n");
    auto p=parseLighting(lighting); auto round=parseLighting(serializeLighting(p));
    check(round.size()==1 && round[0].slot==3,"lighting slot gap preserved");
    check(round[0].name=="Purple #1" && round[0].colours[0]==0xa855f7,"hash in name and colour preserved");
    check(round[0].extra["future"]=="value","unknown extension retained");
    rejects([]{parseLighting("version=2\n[profile]\n");},"future version refused");
    rejects([]{parseLighting("version=1\n[profile]\neffect=garbage\n");},"malformed value refused");
    rejects([]{parseLighting("version=1\n[profile]\nslot=1\n[profile]\nslot=1\n");},"duplicate slot refused");
    rejects([]{parseLighting("version=1\n[profile]\ncolours=FFFFFFF\n");},"out-of-range colour refused");
    auto query=spectrumQuery(0xcc,3);
    check(query[0]==7 && query[1]==0xcc && query[4]==3,"Spectrum query encoding");
    check(matchesSpectrumReply(query,0xcc,3),"matching HID response");
    check(!matchesSpectrumReply(query,0xcc,2),"stale slot rejected");
    check(!matchesSpectrumReply(query,0xcd),"stale opcode rejected");
    check(!matchesSpectrumReply(std::span(query).first(959),0xcc,3),"truncated HID response rejected");
    const std::array<std::uint8_t, 5> compatibility{7, 0xd1, 1, 0, 0};
    const std::array<std::uint8_t, 5> slotReply{7, 0xca, 1, 0, 6};
    const std::array<std::uint8_t, 5> brightnessReply{7, 0xcd, 1, 0, 0};
    const std::array<std::uint8_t, 5> invalidBrightness{7, 0xcd, 1, 0, 10};
    const std::array<std::uint8_t, 5> incompletePayload{7, 0xcd, 2, 0, 0};
    check(matchesSpectrumReply(compatibility, 0xd1), "short hidraw compatibility reply");
    check(matchesSpectrumReply(slotReply, 0xca), "short hidraw slot reply");
    check(matchesSpectrumReply(brightnessReply, 0xcd), "short hidraw brightness reply, zero valid");
    check(!matchesSpectrumReply(slotReply, 0xcd), "short reply with stale opcode rejected");
    check(!matchesSpectrumReply(invalidBrightness, 0xcd), "out-of-range brightness rejected");
    check(!matchesSpectrumReply(incompletePayload, 0xcd), "incomplete short payload rejected");
    rejects([]{spectrumQuery(0xcb,1);},"write opcodes not exposed");
    check(jsonString("a\n\"\\")=="\"a\\u000a\\\"\\\\\"","JSON escapes");
    auto normal=parseChargeTypes("Fast [Standard] Long_Life\n");
    check(normal && normal->current=="Standard" && normal->choices.size()==3,"charge mode list parsed");
    auto fast=parseChargeTypes("[Fast] Standard Long_Life");
    check(fast && fast->current=="Fast","rapid charge selected");
    auto conservation=parseChargeTypes("Fast Standard [Long_Life]");
    check(conservation && conservation->current=="Long_Life","conservation selected");
    for(const auto& invalid:{"","Fast Standard","[Fast] [Standard]","[Fast] Fast","Fast [Future]","Fast [Standard","[Standard]]"})
        check(!parseChargeTypes(invalid),"ambiguous or malformed charge mode refused");
    auto hdr=parseEdidHdr(syntheticEdid({0xe6,0x06,0x05,0x01,139,107,2}));
    check(hdr && hdr->maxNits && std::lround(*hdr->maxNits)==1015,"EDID peak luminance decoded");
    check(hdr && hdr->frameAverageNits && std::lround(*hdr->frameAverageNits)==508,"EDID full-frame luminance decoded");
    check(hdr && hdr->minNits && std::abs(*hdr->minNits-0.000624)<0.00001,"EDID black luminance decoded");
    check(hdr && hdr->pq && !hdr->hlg,"EDID transfer functions decoded");
    auto partial=parseEdidHdr(syntheticEdid({0xe4,0x06,0x05,0x01,139}));
    check(partial && partial->maxNits && !partial->frameAverageNits && !partial->minNits,"absent EDID luminance not invented");
    check(!parseEdidHdr(syntheticEdid({0x43,0x01,0x02,0x03})),"EDID without HDR block has no metadata");
    auto corrupt=syntheticEdid({0xe6,0x06,0x05,0x01,139,107,2}); corrupt[200]^=1;
    check(!parseEdidHdr(corrupt),"EDID checksum enforced");
    check(!parseEdidHdr(syntheticEdid({0xe6,0x06,0x05,0x01,139,107,2}).substr(0,200)),"truncated EDID refused");
    auto overrun=syntheticEdid({0xea,0x06,0x05,0x01,139,107,2});
    check(!parseEdidHdr(overrun),"EDID data block beyond its area refused");
    if(argc==2) {
        auto root=std::filesystem::path(argv[1])/"sysroot"; auto s=Probe(root).read();
        check(s.targetHardware && s.bios=="RGCN36WW","DMI fixture read");
        check(s.profile=="balanced" && s.profileChoices.size()==5,"profile choices read");
        check(s.mode=="offline-fixture","offline fixture explicitly marked");
        bool cpu=false, invalidSensor=false, sleepingGpu=false;
        for(auto& r:s.readings) { if(r.value=="42.5")cpu=true; if(r.value=="999.0")invalidSensor=true; if(r.value=="77.0")sleepingGpu=true; }
        check(cpu && !invalidSensor,"valid sensors only");
        check(!sleepingGpu,"sleeping NVIDIA sensor skipped");
        int gpuStates=0;
        for(const auto& r:s.readings) if(r.name=="NVIDIA runtime power") {
            ++gpuStates;
            check(r.value=="active","GPU power state excludes suspended audio");
        }
        check(gpuStates==1,"only display PCI function reported as NVIDIA GPU");
        check(s.firmwareLimits.size()==2,"invalid firmware range omitted");
        for(const auto& limit:s.firmwareLimits) {
            if(limit.id=="ppt_pl1_spl") check(limit.minimum==40 && limit.maximum==90 && limit.step==1 && limit.current==65,"firmware range and current parsed");
            if(limit.id=="ppt_pl2_sppt") check(!limit.current,"off-step current is unknown");
        }
        check(s.json().find("\"current\":null")!=std::string::npos,"missing current serialized as null, not zero");

        auto value=[](const Snapshot& snapshot,const std::string& name) {
            for(const auto& r:snapshot.readings) if(r.name==name) return r.value;
            return std::string{};
        };
        check(value(s,"Alimentazione esterna")=="online","online AC wins over offline or unknown USB");
        check(value(s,"Capacità piena")=="76.0" && value(s,"Capacità nominale")=="80.0","microWh converted to Wh");
        check(value(s,"Cicli batteria")=="13","battery cycle count read");
        check(value(s,"Potenza batteria")=="12.5","battery microwatts converted to watts");
        check(value(s,"Modalità carica")=="Long_Life","active charge mode exported");
        check(value(s,"Conservazione batteria")=="on" && value(s,"Carica rapida")=="off","conservation and fast charge states follow selected mode");
        check(value(Probe(std::filesystem::path(argv[1])/"absent").read(),"Carica rapida").empty(),"missing charge interface is not off");

        check(value(s,"Luminosità display")=="25","hardware brightness selected over legacy duplicate");
        for(const auto& name:{"backlight-invalid","backlight-outofrange","backlight-ambiguous"})
            check(value(Probe(std::filesystem::path(argv[1])/name).read(),"Luminosità display").empty(),"invalid or ambiguous brightness is unavailable");
        check(value(Probe(std::filesystem::path(argv[1])/"backlight-zero").read(),"Luminosità display")=="0","zero brightness is a valid reading");

        check(value(s,"Capacità rispetto al nominale")=="95","capacity ratio is not a hardware health verdict");
        check(value(s,"Panel peak luminance")=="1015" && value(s,"Panel full-frame luminance")=="508","internal panel HDR values read");
        check(value(s,"Panel black luminance")=="0.0006" && value(s,"Panel HDR transfer")=="PQ","panel black level and transfer read");
        auto fixtures=std::filesystem::path(argv[1]);
        check(value(Probe(fixtures/"power-offline").read(),"Alimentazione esterna")=="offline","all known supplies offline");
        check(value(Probe(fixtures/"power-unknown").read(),"Alimentazione esterna")=="unknown","malformed online is not offline");
        check(value(Probe(fixtures/"absent").read(),"Alimentazione esterna")=="unknown","missing power data is not offline");
        check(value(Probe(fixtures/"power-unknown").read(),"Capacità piena").empty(),"missing battery capacity is not invented");

    }
    std::cout<<count-failures<<"/"<<count<<" checks passed\n"; return failures?1:0;
}

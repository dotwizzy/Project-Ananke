#include "ananke/core.hpp"
#include "ananke/probe.hpp"
#ifdef __linux__
#include "spectrum.hpp"
#endif
#include <fstream>
#include <iostream>
#include <iterator>
#include <stdexcept>
int main(int argc,char** argv) {
    try {
        if(argc==2 && std::string(argv[1])=="--version") { std::cout<<"Ananke Linux 0.1.0 (diagnostic)\n"; return 0; }
        if(argc==2 && std::string(argv[1])=="--demo") { std::cout<<ananke::demoSnapshot().json()<<'\n'; return 0; }
        if((argc==2 || argc==4) && std::string(argv[1])=="--probe") {
            std::filesystem::path root="/";
            if(argc==4) {
                if(std::string(argv[2])!="--root" || !std::filesystem::is_directory(argv[3])) throw std::invalid_argument("Invalid offline root");
                root=std::filesystem::absolute(argv[3]);
            }
#ifndef __linux__
            if(argc!=4) throw std::runtime_error("Live probing requires Linux. Use --probe --root FIXTURE for tests.");
#endif
            auto s=ananke::Probe(root).read(); std::cout<<s.json()<<'\n'; return s.targetHardware?0:2;
        }
#ifdef __linux__
        if (argc == 2 && std::string(argv[1]) == "--spectrum-status") {
            const auto state = ananke::readSpectrum();
            std::cout << "Spectrum slot " << state.slot << "/6, brightness "
                      << state.brightness << "/9\n";
            return 0;
        }
#endif
        if(argc==3 && std::string(argv[1])=="--validate-lighting") {
            std::ifstream file(argv[2],std::ios::binary); if(!file) throw std::runtime_error("Cannot read lighting file");
            if(std::filesystem::file_size(argv[2])>1024*1024) throw std::invalid_argument("Lighting file too large");
            auto p=ananke::parseLighting(std::string(std::istreambuf_iterator<char>(file),{}));
            std::cout<<p.size()<<" valid profiles; hardware was not accessed\n"; return 0;
        }
        std::cout<<"Ananke Linux: --probe [--root FIXTURE] | --demo | --validate-lighting FILE | --spectrum-status | --version\n"
                 <<"Diagnostic build: no hardware write commands.\n";
        return argc==1?0:1;
    } catch(const std::exception& e) { std::cerr<<"Error: "<<e.what()<<'\n'; return 1; }
}

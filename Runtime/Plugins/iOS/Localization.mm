#import <Foundation/Foundation.h>
#include <string>
extern "C" const char* RiseOnLocalizationPreferences() {
    static std::string result;
    NSMutableOrderedSet<NSString*>* preferences = [NSMutableOrderedSet orderedSet];
    [preferences addObjectsFromArray:[[NSBundle mainBundle] preferredLocalizations]];
    [preferences addObjectsFromArray:[NSLocale preferredLanguages]];
    result = [[[preferences array] componentsJoinedByString:@","] UTF8String];
    return result.c_str();
}

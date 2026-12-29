# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
@{
    # left out: layout, naming, style, ShouldProcess, and unused parameters: that rule does not look into functions
    ExcludeRules = @('PSAlignAssignmentStatement', 'PSAvoidLongLines', 'PSAvoidSemicolonsAsLineTerminators', 'PSAvoidTrailingWhitespace', 'PSAvoidUsingDoubleQuotesForConstantString',
        'PSPlaceCloseBrace', 'PSPlaceOpenBrace', 'PSProvideCommentHelp', 'PSUseConsistentIndentation', 'PSUseConsistentWhitespace', 'PSUseCorrectCasing', 'PSUseSingularNouns',
        'PSUseApprovedVerbs', 'PSAvoidUsingWriteHost', 'PSAvoidUsingPositionalParameters', 'PSAvoidUsingCmdletAliases', 'PSAvoidExclaimOperator', 'PSUseShouldProcessForStateChangingFunctions',
        'PSReviewUnusedParameter')
    Rules = @{
        PSUseCompatibleSyntax = @{ Enable = $true; TargetVersions = @('5.1', '7.0') }
        PSUseCompatibleCommands = @{ Enable = $true; TargetProfiles = @('win-48_x64_10.0.17763.0_5.1.17763.316_x64_4.0.30319.42000_framework', 'win-4_x64_10.0.18362.0_7.0.0_x64_3.1.2_core') }
        PSUseCompatibleTypes = @{ Enable = $true; TargetProfiles = @('win-48_x64_10.0.17763.0_5.1.17763.316_x64_4.0.30319.42000_framework', 'win-4_x64_10.0.18362.0_7.0.0_x64_3.1.2_core') }
        PSUseConsistentParameterSetName = @{ Enable = $true }
        PSUseSingleValueFromPipelineParameter = @{ Enable = $true }
        PSUseConsistentParametersKind = @{ Enable = $false }
    }
}

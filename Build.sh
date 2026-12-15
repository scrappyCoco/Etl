# Output all commands
set -o xtrace

# Exit on error
set -e 
set -o pipefail

dotnet tool restore

# On CI the package version is pinned to the pushed tag (vX.Y.Z -> X.Y.Z),
# otherwise it is computed by GitVersion.
if [ -n "$C4F_PACKAGE_VERSION" ]; then
    semVer="${C4F_PACKAGE_VERSION#v}"
else
    semVer=`dotnet gitversion /showvariable SemVer`
fi

versionArgs=("-p:Version=${semVer}")
if [ -n "$C4F_PACKAGE_VERSION" ]; then
    versionArgs+=("-p:DisableGitVersionTask=true")
fi

dotnet build ./src/Build/Build.csproj --configuration Release "${versionArgs[@]}"

# Building Launcher
dotnet build ./src/Launcher/Launcher.csproj --configuration Release --runtime win-x64
dotnet build ./src/Launcher/Launcher.csproj --configuration Release --runtime linux-x64
dotnet build ./src/Launcher/Launcher.csproj --configuration Release --runtime osx-x64
dotnet pack ./src/Launcher/Launcher.csproj --configuration Release "${versionArgs[@]}"

dotnet build ./test/TestData/StageDb/StageDb.sqlproj --configuration Release

sourceVersionPattern="PackageVersion Include=\"Coding4Fun.Etl.Build\" Version=\"[0-9]*.[0-9]*.[0-9]*\""
replacementPattern="PackageVersion Include=\"Coding4Fun.Etl.Build\" Version=\"${semVer}\""
sedCommand="s/${sourceVersionPattern}/${replacementPattern}/g"
sed -i "${sedCommand}" "Directory.Packages.props"

sourceVersionPattern="PackageVersion Include=\"Coding4Fun.Etl.Launcher\" Version=\"[0-9]*.[0-9]*.[0-9]*\""
replacementPattern="PackageVersion Include=\"Coding4Fun.Etl.Launcher\" Version=\"${semVer}\""
sedCommand="s/${sourceVersionPattern}/${replacementPattern}/g"
sed -i "${sedCommand}" "Directory.Packages.props"

dotnet restore ./test/TestData/CoreDb/CoreDb.sqlproj --configfile ./test/TestData/CoreDb/nuget.config
dotnet build ./test/TestData/CoreDb/CoreDb.sqlproj --configuration Release --no-restore
dotnet test ./test/BuildTest/BuildTest.csproj
dotnet test ./test/IntegrationTest/IntegrationTest.csproj

echo "${semVer}"

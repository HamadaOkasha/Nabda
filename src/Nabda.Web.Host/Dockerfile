FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src
COPY ["Directory.Build.props", "NuGet.Config", "./"]
COPY ["src/Nabda.Web.Host/Nabda.Web.Host.csproj", "src/Nabda.Web.Host/"]
COPY ["src/Nabda.Web.Core/Nabda.Web.Core.csproj", "src/Nabda.Web.Core/"]
COPY ["src/Nabda.Application/Nabda.Application.csproj", "src/Nabda.Application/"]
COPY ["src/Nabda.Core/Nabda.Core.csproj", "src/Nabda.Core/"]
COPY ["src/Nabda.EntityFrameworkCore/Nabda.EntityFrameworkCore.csproj", "src/Nabda.EntityFrameworkCore/"]
WORKDIR "/src/src/Nabda.Web.Host"
RUN dotnet restore 

WORKDIR /src
COPY ["src/Nabda.Web.Host", "src/Nabda.Web.Host"]
COPY ["src/Nabda.Web.Core", "src/Nabda.Web.Core"]
COPY ["src/Nabda.Application", "src/Nabda.Application"]
COPY ["src/Nabda.Core", "src/Nabda.Core"]
COPY ["src/Nabda.EntityFrameworkCore", "src/Nabda.EntityFrameworkCore"]
WORKDIR "/src/src/Nabda.Web.Host"
RUN dotnet publish -c Release -o /publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# Port 8080, because a user without root rights cannot be relied on to open port 80
ENV Kestrel__Endpoints__Http__Url=http://+:8080
EXPOSE 8080
WORKDIR /app
COPY --from=build /publish .
# The API writes only to the log folder, the folder of uploaded files (FileStorage__RootPath) and the folder of its keys
# (DataProtection__KeysPath)
RUN mkdir -p App_Data/Logs /nabda-files /nabda-keys && chown -R $APP_UID App_Data /nabda-files /nabda-keys
USER $APP_UID
ENTRYPOINT ["dotnet", "Nabda.Web.Host.dll"]

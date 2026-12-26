FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build

WORKDIR /src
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
EXPOSE 80
WORKDIR /app
COPY --from=build /publish .
ENTRYPOINT ["dotnet", "Nabda.Web.Host.dll"]

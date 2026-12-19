FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/LemkeLab.Dashboard/LemkeLab.Dashboard.csproj src/LemkeLab.Dashboard/
RUN dotnet restore src/LemkeLab.Dashboard/LemkeLab.Dashboard.csproj
COPY src/LemkeLab.Dashboard/ src/LemkeLab.Dashboard/
RUN dotnet publish src/LemkeLab.Dashboard/LemkeLab.Dashboard.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
USER 1654:1654
EXPOSE 8080 8081
ENTRYPOINT ["dotnet", "LemkeLab.Dashboard.dll"]

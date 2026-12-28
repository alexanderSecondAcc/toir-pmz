# Общий для всех сервисов: docker build --build-arg PROJECT=CoreService .
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG PROJECT
WORKDIR /app
COPY Directory.Build.props ./
COPY src/ src/
RUN dotnet publish src/$PROJECT -c Release -o /out

FROM mcr.microsoft.com/dotnet/aspnet:9.0
ARG PROJECT
ENV APP=$PROJECT.dll
WORKDIR /app
COPY --from=build /out .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet $APP"]

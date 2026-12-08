using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace PathClone
{
    class Program
    {
        private const string ConnectionStringDev =
            "Data Source=AAM-DBTEST-SRVR;Initial Catalog=MAINSILA;User ID=efactura;Password=a@jd0r0;TrustServerCertificate=True";

        private const string ConnectionStringProd =
            "Data Source=DB-SERVER;Initial Catalog=MAINSILA;User ID=efactura;Password=a@jd0r0;TrustServerCertificate=True";

        private const string DeletedFolderName = "Eliminados";

        static List<int> documentsCollectionIds = new List<int>();
        static string selectedEnvironment = "DEV";

        static string CurrentIdsText =>
            documentsCollectionIds.Count == 0 ? "sin configurar" : string.Join(", ", documentsCollectionIds);

        static async Task Main(string[] args)
        {
            Console.WriteLine("=== PathClone ===");
            Console.WriteLine();

            bool running = true;
            while (running)
            {
                ShowMenu();
                string? option = Console.ReadLine()?.Trim();

                switch (option)
                {
                    case "1":
                        AskDocumentsCollectionId();
                        break;
                    case "2":
                        ShowCurrentValue();
                        break;
                    case "3":
                        AskEnvironment();
                        break;
                    case "4":
                        await RunForEachIdAsync(async id => { await GetFullRootPathExampleAsync(id); return true; });
                        break;
                    case "5":
                        await RunForEachIdAsync(GenerateExpedientPathsAsync);
                        break;
                    case "6":
                        await FindDocumentsCollectionIdAsync();
                        break;
                    case "7":
                        await RunForEachIdAsync(CopyDeletedFolderAsync);
                        break;
                    case "8":
                        running = false;
                        Console.WriteLine("Saliendo...");
                        break;
                    default:
                        Console.WriteLine("Opción no válida. Intente de nuevo.");
                        break;
                }

                Console.WriteLine();
            }
        }

        static void ShowMenu()
        {
            Console.WriteLine("Menú:");
            Console.WriteLine($"  1. Ingresar DocumentsCollectionId(s) (actual: {CurrentIdsText})");
            Console.WriteLine("  2. Ver DocumentsCollectionId(s) actual(es)");
            Console.WriteLine($"  3. Seleccionar ambiente (actual: {selectedEnvironment})");
            Console.WriteLine("  4. Obtener FullRootPath (prueba Dapper)");
            Console.WriteLine("  5. Generar paths y copiar expediente (PROD → DEV)");
            Console.WriteLine("  6. Buscar DocumentsCollectionId por Pedimento, Patente y Aduana");
            Console.WriteLine("  7. Copiar carpeta Eliminados del expediente (PROD → DEV)");
            Console.WriteLine("  8. Salir");
            Console.Write("Seleccione una opción: ");
        }

        static void AskDocumentsCollectionId()
        {
            Console.Write("Ingrese DocumentsCollectionId (uno o varios separados por coma o espacio): ");
            string? input = Console.ReadLine()?.Trim();

            if (string.IsNullOrWhiteSpace(input))
            {
                Console.WriteLine("El valor no puede estar vacío.");
                return;
            }

            string[] tokens = input!.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var invalid = tokens.Where(t => !int.TryParse(t, out _)).ToList();

            if (invalid.Count > 0)
            {
                Console.WriteLine($"Valores no válidos (deben ser números enteros): {string.Join(", ", invalid)}");
                Console.WriteLine("No se modificaron los DocumentsCollectionId actuales.");
                return;
            }

            var ids = tokens.Select(int.Parse).ToList();
            var distinctIds = ids.Distinct().ToList();

            if (distinctIds.Count < ids.Count)
            {
                Console.WriteLine($"AVISO: Se omitieron {ids.Count - distinctIds.Count} Id(s) duplicado(s).");
            }

            documentsCollectionIds = distinctIds;
            Console.WriteLine($"DocumentsCollectionId(s) guardado(s) ({documentsCollectionIds.Count}): {CurrentIdsText}");
        }

        // Ejecuta la acción para cada Id configurado. Si la acción devuelve false (ej. ESC), se detiene el lote.
        static async Task RunForEachIdAsync(Func<int, Task<bool>> action)
        {
            if (documentsCollectionIds.Count == 0)
            {
                Console.WriteLine("Configure primero al menos un DocumentsCollectionId válido (opción 1).");
                return;
            }

            int total = documentsCollectionIds.Count;
            var ids = documentsCollectionIds.ToList();

            for (int i = 0; i < total; i++)
            {
                if (total > 1)
                {
                    Console.WriteLine();
                    Console.WriteLine($"########## Expediente {ids[i]} ({i + 1}/{total}) ##########");
                }

                if (!await action(ids[i]))
                {
                    Console.WriteLine();
                    Console.WriteLine($"Proceso detenido. Expedientes pendientes sin procesar: {total - i - 1}");
                    return;
                }
            }

            if (total > 1)
            {
                Console.WriteLine();
                Console.WriteLine($"=== Lote terminado: {total} expediente(s) procesado(s) ===");
            }
        }

        static async Task FindDocumentsCollectionIdAsync()
        {
            string? firstInput = AskRequired("Pedimento (o formato completo PatenteAduanaPedimento, 14 dígitos)");
            if (firstInput is null) return;

            string pedimento;
            string? patente;
            string? aduana;

            if (TryParseFullPedimento(firstInput, out string fullPatente, out string fullAduana, out string fullPedimento))
            {
                patente = fullPatente;
                aduana = fullAduana;
                pedimento = fullPedimento;
                Console.WriteLine($"Formato completo detectado → Patente: {patente}, Aduana: {aduana}, Pedimento: {pedimento}");
            }
            else
            {
                pedimento = firstInput;

                patente = AskRequired("Patente");
                if (patente is null) return;

                aduana = AskRequired("Aduana");
                if (aduana is null) return;
            }

            // Se limpia el Id anterior para no seguir trabajando con un expediente distinto si esta búsqueda falla.
            documentsCollectionIds = new List<int>();

            var repository = new DigitalRecordsRepository(GetConnectionString());
            Console.WriteLine($"Consultando en ambiente {selectedEnvironment}...");

            try
            {
                var matches = new List<CustomsDeclarationMatch>(
                    await repository.FindDocumentsCollectionIdsAsync(pedimento, patente, aduana));

                if (matches.Count == 0 && selectedEnvironment == "DEV")
                {
                    Console.WriteLine("AVISO: No está dado de alta en DEV. Buscando el Id en PROD...");
                    var prodRepository = new DigitalRecordsRepository(ConnectionStringProd);
                    matches = new List<CustomsDeclarationMatch>(
                        await prodRepository.FindDocumentsCollectionIdsAsync(pedimento, patente, aduana));

                    if (matches.Count > 0)
                    {
                        Console.WriteLine("       Id obtenido de PROD.");
                    }
                }

                if (matches.Count == 0)
                {
                    string where = selectedEnvironment == "DEV" ? "PROD ni en DEV" : "PROD";
                    Console.WriteLine();
                    Console.WriteLine($"ERROR: El expediente Patente {patente}, Aduana {aduana}, Pedimento {pedimento} no existe en {where}.");
                    Console.WriteLine("       No se puede construir el path. DocumentsCollectionId queda sin configurar.");
                    return;
                }

                CustomsDeclarationMatch selected;

                if (matches.Count == 1)
                {
                    selected = matches[0];
                }
                else
                {
                    Console.WriteLine($"Se encontraron {matches.Count} registros:");
                    for (int i = 0; i < matches.Count; i++)
                    {
                        var m = matches[i];
                        Console.WriteLine($"  {i + 1}. Id: {m.Id} | Activo: {(m.Active ? "Sí" : "No")} | Fecha pago: {m.PaymentDate:yyyy-MM-dd}");
                    }

                    Console.Write("Seleccione uno: ");
                    string? choice = Console.ReadLine()?.Trim();
                    if (!int.TryParse(choice, out int index) || index < 1 || index > matches.Count)
                    {
                        Console.WriteLine("Opción no válida. DocumentsCollectionId queda sin configurar.");
                        return;
                    }

                    selected = matches[index - 1];
                }

                documentsCollectionIds = new List<int> { selected.Id };
                Console.WriteLine($"DocumentsCollectionId guardado: {CurrentIdsText}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR al consultar la base de datos: {ex.Message}");
                Console.WriteLine("       DocumentsCollectionId queda sin configurar.");
            }
        }

        // Formato: Patente (4) + Aduana (3) + Pedimento (7). Ej: 39890716050584 → 3989 / 071 / 6050584
        static bool TryParseFullPedimento(string input, out string patente, out string aduana, out string pedimento)
        {
            string digits = input.Replace(" ", "").Replace("-", "");

            if (digits.Length == 14 && digits.All(char.IsDigit))
            {
                patente = digits.Substring(0, 4);
                aduana = digits.Substring(4, 3);
                pedimento = digits.Substring(7, 7);
                return true;
            }

            patente = aduana = pedimento = string.Empty;
            return false;
        }

        static string? AskRequired(string fieldName)
        {
            Console.Write($"Ingrese {fieldName}: ");
            string? input = Console.ReadLine()?.Trim();

            if (string.IsNullOrWhiteSpace(input))
            {
                Console.WriteLine($"{fieldName} no puede estar vacío.");
                return null;
            }

            return input;
        }

        static void ShowCurrentValue()
        {
            if (documentsCollectionIds.Count == 0)
            {
                Console.WriteLine("DocumentsCollectionId no ha sido configurado.");
                return;
            }

            Console.WriteLine($"DocumentsCollectionId(s) actual(es) ({documentsCollectionIds.Count}): {CurrentIdsText}");
        }

        static void AskEnvironment()
        {
            Console.WriteLine("Seleccione ambiente:");
            Console.WriteLine("  1. DEV  (AAM-DBTEST-SRVR)");
            Console.WriteLine("  2. PROD (DB-SERVER)");
            Console.Write("Opción: ");

            string? option = Console.ReadLine()?.Trim();

            switch (option)
            {
                case "1":
                    selectedEnvironment = "DEV";
                    break;
                case "2":
                    selectedEnvironment = "PROD";
                    break;
                default:
                    Console.WriteLine("Opción no válida.");
                    return;
            }

            Console.WriteLine($"Ambiente seleccionado: {selectedEnvironment}");
        }

        static string GetConnectionString()
        {
            return selectedEnvironment == "PROD"
                ? ConnectionStringProd
                : ConnectionStringDev;
        }

        static async Task GetFullRootPathExampleAsync(int id)
        {
            string connectionString = GetConnectionString();
            var repository = new DigitalRecordsRepository(connectionString);

            Console.WriteLine($"Consultando en ambiente {selectedEnvironment}...");

            try
            {
                if (selectedEnvironment != "DEV")
                {
                    string? fullRootPath = await repository.GetFullRootPathAsync(id);
                    Console.WriteLine(fullRootPath is not null
                        ? $"FullRootPath: {fullRootPath}"
                        : $"No se encontró FullRootPath para DocumentsCollectionId {id}.");
                    return;
                }

                // DEV: se valida contra PROD, que es la fuente de verdad del FullRootPath.
                DocumentsCollectionInfo? devInfo = await repository.GetCollectionInfoAsync(id);

                Console.WriteLine("Validando contra PROD...");
                var prodRepository = new DigitalRecordsRepository(ConnectionStringProd);
                DocumentsCollectionInfo? prodInfo;
                try
                {
                    prodInfo = await prodRepository.GetCollectionInfoAsync(id);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"AVISO: No se pudo consultar PROD ({ex.Message}). No se validó el FullRootPath.");
                    prodInfo = null;
                    if (devInfo is not null)
                    {
                        string? devOnly = await repository.GetFullRootPathAsync(id);
                        Console.WriteLine($"FullRootPath (DEV, sin validar): {devOnly}");
                    }
                    return;
                }

                if (prodInfo is null)
                {
                    if (devInfo is null)
                    {
                        Console.WriteLine($"No se encontró el expediente {id} ni en DEV ni en PROD.");
                        return;
                    }

                    Console.WriteLine($"AVISO: El expediente {id} no existe en PROD. Se usa el FullRootPath de DEV sin validar.");
                    Console.WriteLine($"FullRootPath: {await repository.GetFullRootPathAsync(id)}");
                    return;
                }

                bool matches = devInfo is not null
                    && devInfo.Year == prodInfo.Year
                    && SameRelativePath(devInfo.FullRootPath, prodInfo.FullRootPath);

                if (devInfo is null)
                {
                    Console.WriteLine($"AVISO: El expediente {id} no está dado de alta en DEV.");
                }
                else if (!matches)
                {
                    Console.WriteLine($"AVISO: El FullRootPath de DEV no coincide con PROD para el expediente {id}.");
                    Console.WriteLine($"       DEV:  Year {devInfo.Year}, FullRootPath {devInfo.FullRootPath}");
                    Console.WriteLine($"       PROD: Year {prodInfo.Year}, FullRootPath {prodInfo.FullRootPath}");

                    if (devInfo.Year == prodInfo.Year)
                    {
                        Console.Write("¿Actualizar el FullRootPath de DEV con el de PROD? (s/N): ");
                        string? answer = Console.ReadLine()?.Trim();
                        if (string.Equals(answer, "s", StringComparison.OrdinalIgnoreCase))
                        {
                            int rows = await repository.UpdateFullRootPathAsync(id, prodInfo.FullRootPath);
                            Console.WriteLine(rows == 1
                                ? $"FullRootPath de DEV actualizado a: {prodInfo.FullRootPath}"
                                : $"AVISO: Se esperaba actualizar 1 registro y se actualizaron {rows}.");
                        }
                        else
                        {
                            Console.WriteLine("No se actualizó DEV.");
                        }
                    }
                    else
                    {
                        Console.WriteLine("       El Year también difiere; no se ofrece actualizar solo el FullRootPath.");
                    }
                }

                // Root de DEV (por el año de PROD) + parte final (FullRootPath) de PROD.
                string? pathDev = await repository.GetRelativePathByYearAsync(prodInfo.Year);

                if (pathDev is null)
                {
                    Console.WriteLine($"No se encontró Path (root) en DEV para el año {prodInfo.Year}.");
                    return;
                }

                string mergedPath = CombinePath(pathDev, prodInfo.FullRootPath);

                if (!matches)
                {
                    Console.WriteLine("       Se generó el path con el root de DEV y la parte final (FullRootPath) de PROD.");
                    Console.WriteLine($"Root DEV:           {pathDev}");
                    Console.WriteLine($"FullRootPath PROD:  {prodInfo.FullRootPath}");
                }
                else
                {
                    Console.WriteLine("FullRootPath validado: DEV coincide con PROD.");
                }

                Console.WriteLine($"FullRootPath:       {mergedPath}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error al consultar la base de datos: {ex.Message}");
            }
        }

        // Devuelve false si el usuario canceló con ESC (para detener el lote).
        static async Task<bool> GenerateExpedientPathsAsync(int id)
        {
            try
            {
                var paths = await ResolveExpedientPathsAsync(id);
                if (paths is null) return true;

                return CopyRootFiles(paths.Value.RootPathProd, paths.Value.RootPathDev);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                return true;
            }
        }

        static async Task<bool> CopyDeletedFolderAsync(int id)
        {
            try
            {
                var paths = await ResolveExpedientPathsAsync(id);
                if (paths is null) return true;

                string deletedProd = Path.Combine(paths.Value.RootPathProd, DeletedFolderName);
                string deletedDev = Path.Combine(paths.Value.RootPathDev, DeletedFolderName);

                Console.WriteLine();
                Console.WriteLine($"eliminadosProd: {deletedProd}");
                Console.WriteLine($"eliminadosDev:  {deletedDev}");

                return CopyRootFiles(deletedProd, deletedDev);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                return true;
            }
        }

        // Obtiene rootPathProd y rootPathDev. Si el expediente no está en DEV, usa root de DEV + FullRootPath de PROD.
        static async Task<(string RootPathProd, string RootPathDev)?> ResolveExpedientPathsAsync(int id)
        {
            var prodRepository = new DigitalRecordsRepository(ConnectionStringProd);
            var devRepository = new DigitalRecordsRepository(ConnectionStringDev);

            {
                Console.WriteLine("Consultando PROD (CollectionInfo)...");
                DocumentsCollectionInfo? collectionInfo = await prodRepository.GetCollectionInfoAsync(id);

                if (collectionInfo is null)
                {
                    Console.WriteLine("No se encontró información del expediente en PROD.");
                    return null;
                }

                Console.WriteLine("Consultando DEV (CollectionInfo)...");
                DocumentsCollectionInfo? devCollectionInfo = await devRepository.GetCollectionInfoAsync(id);

                bool usingProdFallback = devCollectionInfo is null;
                DocumentsCollectionInfo devSource = devCollectionInfo ?? collectionInfo;

                Console.WriteLine($"Consultando paths por año (PROD {collectionInfo.Year}, DEV {devSource.Year})...");
                string? pathProd = await prodRepository.GetRelativePathByYearAsync(collectionInfo.Year);
                string? pathDev = await devRepository.GetRelativePathByYearAsync(devSource.Year);

                if (pathProd is null)
                {
                    Console.WriteLine($"No se encontró Path en PROD para el año {collectionInfo.Year}.");
                    return null;
                }

                if (pathDev is null)
                {
                    Console.WriteLine($"No se encontró Path en DEV para el año {devSource.Year}.");
                    return null;
                }

                string rootPathProd = CombinePath(pathProd, collectionInfo.FullRootPath);
                string rootPathDev = CombinePath(pathDev, devSource.FullRootPath);

                if (usingProdFallback)
                {
                    Console.WriteLine();
                    Console.WriteLine($"AVISO: El expediente {id} no está dado de alta en DEV.");
                    Console.WriteLine("       Se usará el root de DEV y la parte final (FullRootPath) de PROD.");
                }

                Console.WriteLine();
                Console.WriteLine($"Year PROD:         {collectionInfo.Year}");
                Console.WriteLine($"Year DEV:          {devSource.Year}{(usingProdFallback ? " (tomado de PROD)" : "")}");
                Console.WriteLine($"pathProd:          {pathProd}");
                Console.WriteLine($"pathDev:           {pathDev}");
                Console.WriteLine($"fullRootPath PROD: {collectionInfo.FullRootPath}");
                Console.WriteLine($"fullRootPath DEV:  {devSource.FullRootPath}{(usingProdFallback ? " (tomado de PROD)" : "")}");
                Console.WriteLine();
                Console.WriteLine($"rootPathProd:  {rootPathProd}");
                Console.WriteLine($"rootPathDev:   {rootPathDev}");

                return (rootPathProd, rootPathDev);
            }
        }

        // Devuelve false si el usuario detuvo la copia con ESC.
        static bool CopyRootFiles(string sourcePath, string destinationPath)
        {
            Console.WriteLine();
            Console.WriteLine("=== Copiando archivos ===");

            if (!Directory.Exists(sourcePath))
            {
                Console.WriteLine($"La carpeta origen no existe: {sourcePath}");
                return true;
            }

            if (!Directory.Exists(destinationPath))
            {
                Console.WriteLine($"Creando carpeta destino: {destinationPath}");
                Directory.CreateDirectory(destinationPath);
            }

            string[] files = Directory.GetFiles(sourcePath);

            if (files.Length == 0)
            {
                Console.WriteLine($"No se encontraron archivos en: {sourcePath}");
                return true;
            }

            Console.WriteLine($"Origen:  {sourcePath}");
            Console.WriteLine($"Destino: {destinationPath}");
            Console.WriteLine($"Archivos a copiar: {files.Length}");
            Console.WriteLine("(Presione ESC para detener la copia)");
            Console.WriteLine();

            ClearKeyBuffer();

            int copied = 0;
            int failed = 0;
            bool cancelled = false;

            for (int i = 0; i < files.Length; i++)
            {
                if (EscapePressed())
                {
                    cancelled = true;
                    Console.WriteLine();
                    Console.WriteLine($"Copia detenida por el usuario. Pendientes sin copiar: {files.Length - i}");
                    break;
                }

                string sourceFile = files[i];
                string fileName = Path.GetFileName(sourceFile);
                string destFile = Path.Combine(destinationPath, fileName);

                Console.Write($"[{i + 1}/{files.Length}] {fileName} ... ");

                try
                {
                    File.Copy(sourceFile, destFile, overwrite: true);
                    Console.WriteLine("OK");
                    copied++;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"ERROR ({ex.Message})");
                    failed++;
                }
            }

            Console.WriteLine();
            Console.WriteLine($"{(cancelled ? "Copia cancelada" : "Copia finalizada")}. Exitosos: {copied}, Fallidos: {failed}");
            return !cancelled;
        }

        static bool EscapePressed()
        {
            try
            {
                while (Console.KeyAvailable)
                {
                    if (Console.ReadKey(intercept: true).Key == ConsoleKey.Escape)
                        return true;
                }
            }
            catch (InvalidOperationException)
            {
                // Entrada redirigida: no hay teclado disponible.
            }

            return false;
        }

        static void ClearKeyBuffer()
        {
            try
            {
                while (Console.KeyAvailable)
                    Console.ReadKey(intercept: true);
            }
            catch (InvalidOperationException)
            {
            }
        }

        static bool SameRelativePath(string a, string b)
        {
            return string.Equals(a.Trim().Trim('\\'), b.Trim().Trim('\\'), StringComparison.OrdinalIgnoreCase);
        }

        static string CombinePath(string path, string fullRootPath)
        {
            return path.TrimEnd('\\') + "\\" + fullRootPath.TrimStart('\\');
        }
    }
}

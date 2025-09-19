#nullable enable
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Linq;

class Persona
{
    public string Dni { get; set; } = string.Empty;
    public string Nombres { get; set; } = string.Empty;
    public string ApellidoPaterno { get; set; } = string.Empty;
    public string ApellidoMaterno { get; set; } = string.Empty;
    public string FechaNacimiento { get; set; } = string.Empty;
}

class ResultadoNombre
{
    public string Dni { get; set; } = string.Empty;
    public string Nombres { get; set; } = string.Empty;
}

// Respuesta de https://dniperu.com/querySelector => { "mensaje": "líneas..." }
class NombresResponse { public string? mensaje { get; set; } }

// Respuesta de admin-ajax.php?action=buscar_fecha => { success: true, data: {...} }
class FechaData
{
    public string? dni { get; set; }
    public string? fechaNacimiento { get; set; }
    public string? nombres { get; set; }
}
class FechaResponse
{
    public bool success { get; set; }
    public FechaData? data { get; set; }
}

class Program
{
    // Fallback nonces (puedes actualizarlos si cambian)
    const string DEFAULT_SECURITY_BUSCAR_DNI = "e8ba6ff50f";  // tu token para action=buscar_dni
    const string DEFAULT_SECURITY_BUSCAR_FECHA = "2019538ded"; // token conocido para action=buscar_fecha

    static async Task Main()
    {
        while (true)
        {
            Console.WriteLine("\n=== SOCIOVIP - CONSULTAS ===");
            Console.WriteLine("1) Buscar datos por DNI");
            Console.WriteLine("2) Buscar DNI por Nombres y Apellidos");
            Console.WriteLine("0) Salir");
            Console.Write("Elige una opción: ");
            var opt = Console.ReadLine();

            if (opt == "0") break;

            switch (opt)
            {
                case "1":
                    await FlujoPorDni();
                    break;
                case "2":
                    await FlujoPorNombre();
                    break;
                default:
                    Console.WriteLine("Opción inválida.");
                    break;
            }
        }
    }

    // ----------------- Opción 1: por DNI -----------------
    static async Task FlujoPorDni()
    {
        Console.Write("Ingrese su DNI (8 dígitos): ");
        var dni = Console.ReadLine();

        if (string.IsNullOrWhiteSpace(dni) || dni.Length != 8)
        {
            Console.WriteLine("DNI inválido.");
            return;
        }

        var persona = await ConsultarPorDni(dni);

        if (persona is null)
        {
            Console.WriteLine("No se encontraron datos.");
            return;
        }

        Console.WriteLine("\n==== RESULTADO ====");
        Console.WriteLine($"DNI: {persona.Dni}");
        Console.WriteLine($"Nombres: {persona.Nombres}");
        Console.WriteLine($"Apellido Paterno: {persona.ApellidoPaterno}");
        Console.WriteLine($"Apellido Materno: {persona.ApellidoMaterno}");
        Console.WriteLine($"Fecha de Nacimiento: {persona.FechaNacimiento}");
    }

    // ----------------- Opción 2: por Nombre -----------------
    static void MostrarPersona(Persona p)
{
    Console.WriteLine("\n==== RESULTADO DETALLADO ====");
    Console.WriteLine($"DNI: {p.Dni}");
    Console.WriteLine($"Nombres: {p.Nombres}");
    Console.WriteLine($"Apellido Paterno: {p.ApellidoPaterno}");
    Console.WriteLine($"Apellido Materno: {p.ApellidoMaterno}");
    Console.WriteLine($"Fecha de Nacimiento: {p.FechaNacimiento}");
}

static async Task FlujoPorNombre()
{
    Console.Write("Nombres: ");
    var nombres = Console.ReadLine() ?? string.Empty;
    Console.Write("Apellido Paterno: ");
    var apPat = Console.ReadLine() ?? string.Empty;
    Console.Write("Apellido Materno: ");
    var apMat = Console.ReadLine() ?? string.Empty;

    if (string.IsNullOrWhiteSpace(nombres) &&
        string.IsNullOrWhiteSpace(apPat) &&
        string.IsNullOrWhiteSpace(apMat))
    {
        Console.WriteLine("Debes ingresar al menos un campo.");
        return;
    }

    var resultados = await BuscarDniPorNombre(nombres, apPat, apMat);

    if (resultados.Count == 0)
    {
        Console.WriteLine("Sin resultados.");
        return;
    }

    // --- Priorizar exactos (normalizados) ---
    var objetivo = Normalizar($"{nombres} {apPat} {apMat}");
    bool EsExacto(ResultadoNombre r) => Normalizar(r.Nombres) == objetivo;

    var exactos = resultados.Where(EsExacto).ToList();
    if (exactos.Count == 1)
    {
        // Coincidencia exacta única -> consultar de frente
        var elegido = exactos[0];
        var persona = await ConsultarPorDni(elegido.Dni);
        if (persona is null) { Console.WriteLine("No se pudieron obtener los detalles del DNI."); return; }
        MostrarPersona(persona);
        return;
    }
    else if (exactos.Count > 1)
    {
        // Varias coincidencias exactas -> mostrar y pedir selección
        Console.WriteLine("\n=== Coincidencias exactas ===");
        for (int i = 0; i < exactos.Count; i++)
            Console.WriteLine($"{i + 1}) DNI: {exactos[i].Dni}  |  Nombre: {exactos[i].Nombres}");

        Console.Write("\nElige un número para ver detalles (Enter para cancelar): ");
        var sel = Console.ReadLine();
        if (int.TryParse(sel, out var idx) && idx >= 1 && idx <= exactos.Count)
        {
            var elegido = exactos[idx - 1];
            var persona = await ConsultarPorDni(elegido.Dni);
            if (persona is null) { Console.WriteLine("No se pudieron obtener los detalles del DNI."); return; }
            MostrarPersona(persona);
        }
        return;
    }

    // Si no hay exactos, ordenamos por cercanía (exactos primero = ninguno) y listamos todo:
    resultados = resultados
        .OrderBy(r => Normalizar(r.Nombres)) // orden alfabético estable
        .ToList();

    Console.WriteLine("\n=== Resultados ===");
    for (int i = 0; i < resultados.Count; i++)
        Console.WriteLine($"{i + 1}) DNI: {resultados[i].Dni}  |  Nombre: {resultados[i].Nombres}");

    Console.Write("\nElige un número para ver detalles (Enter para cancelar): ");
    var selAll = Console.ReadLine();
    if (int.TryParse(selAll, out var idxAll) && idxAll >= 1 && idxAll <= resultados.Count)
    {
        var elegido = resultados[idxAll - 1];
        var persona = await ConsultarPorDni(elegido.Dni);
        if (persona is null) { Console.WriteLine("No se pudieron obtener los detalles del DNI."); return; }
        MostrarPersona(persona);
    }
}


    // ===================== Helpers =====================

    // Normaliza texto: quita acentos, pasa a mayúsculas y colapsa espacios.
    static string Normalizar(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var formD = s.Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            var uc = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (uc != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        }
        var sinAcentos = sb.ToString().Normalize(NormalizationForm.FormC);
        return Regex.Replace(sinAcentos, @"\s+", " ").Trim();
    }

    // Obtiene el nonce "security" desde la página (según el action esperado)
    static async Task<string?> ObtenerNonceAsync(HttpClient client, string urlPagina, string actionEsperada)
{
    try
    {
        client.DefaultRequestHeaders.Clear();
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");

        // No usar GetStringAsync (lanza en 404). Mejor GetAsync y validar.
        var resp = await client.GetAsync(urlPagina);
        if (!resp.IsSuccessStatusCode) return null;

        var html = await resp.Content.ReadAsStringAsync();

        // 1) Busca inputs contiguos action/security en el HTML
        string pattern1 = "name=['\"]action['\"][^>]*value=['\"]" + Regex.Escape(actionEsperada) + "['\"][\\s\\S]*?name=['\"]security['\"][^>]*value=['\"]([A-Za-z0-9]+)['\"]";
        var m = Regex.Match(html, pattern1, RegexOptions.IgnoreCase | RegexOptions.Singleline);

        if (!m.Success)
        {
            // 2) Alternativa: nonce embebido en JS
            string pattern2 = "['\"]security['\"]\\s*:\\s*['\"]([A-Za-z0-9]+)['\"]\\s*,\\s*['\"]action['\"]\\s*:\\s*['\"]" + Regex.Escape(actionEsperada) + "['\"]";
            m = Regex.Match(html, pattern2, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        }

        return m.Success ? m.Groups[1].Value : null;
    }
    catch
    {
        return null; // ante cualquier fallo de red/SSL/etc
    }
}


    // ================= Lógica por DNI =================
    static async Task<Persona?> ConsultarPorDni(string dni)
    {
        var persona = new Persona { Dni = dni };
        using var client = new HttpClient();

        // 1) Nombres y apellidos (querySelector)
        var endpoint1 = "https://dniperu.com/querySelector";
        var form1 = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            { "dni4", dni },
            { "Buscar", "Buscar" }
        });

        client.DefaultRequestHeaders.Clear();
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
        client.DefaultRequestHeaders.Add("Referer", "https://dniperu.com/");
        var resp1 = await client.PostAsync(endpoint1, form1);
        var contenido1 = await resp1.Content.ReadAsStringAsync();

        var nombresResp = JsonConvert.DeserializeObject<NombresResponse>(contenido1);
        var mensaje = nombresResp?.mensaje;

        if (!string.IsNullOrEmpty(mensaje))
        {
            foreach (var linea in mensaje.Split('\n'))
            {
                if (linea.StartsWith("Nombres:"))
                    persona.Nombres = linea.Replace("Nombres:", "").Trim();
                else if (linea.StartsWith("Apellido Paterno:"))
                    persona.ApellidoPaterno = linea.Replace("Apellido Paterno:", "").Trim();
                else if (linea.StartsWith("Apellido Materno:"))
                    persona.ApellidoMaterno = linea.Replace("Apellido Materno:", "").Trim();
            }
        }

        // 2) Fecha de nacimiento (admin-ajax -> buscar_fecha) con nonce dinámico + fallback
        var urlPaginaFecha = "https://dniperu.com/fecha-de-nacimiento-con-dni/";
        var nonceFecha = await ObtenerNonceAsync(client, urlPaginaFecha, "buscar_fecha");
        if (string.IsNullOrEmpty(nonceFecha))
        {
            nonceFecha = DEFAULT_SECURITY_BUSCAR_FECHA; // Fallback si no se pudo raspar
        }

        var endpoint2 = "https://dniperu.com/wp-admin/admin-ajax.php";
        var form2 = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            { "dni", dni },
            { "company", "" },
            { "action", "buscar_fecha" },
            { "security", nonceFecha! }
        });

        client.DefaultRequestHeaders.Clear();
        client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
        client.DefaultRequestHeaders.Add("Referer", urlPaginaFecha);
        var resp2 = await client.PostAsync(endpoint2, form2);
        var contenido2 = await resp2.Content.ReadAsStringAsync();

        var fechaResp = JsonConvert.DeserializeObject<FechaResponse>(contenido2);
        if (fechaResp?.success == true && fechaResp.data?.fechaNacimiento is string fn && !string.IsNullOrWhiteSpace(fn))
        {
            persona.FechaNacimiento = fn.Trim();
        }

        var tieneAlgo = !string.IsNullOrWhiteSpace(persona.Nombres)
                        || !string.IsNullOrWhiteSpace(persona.ApellidoPaterno)
                        || !string.IsNullOrWhiteSpace(persona.ApellidoMaterno)
                        || !string.IsNullOrWhiteSpace(persona.FechaNacimiento);

        return tieneAlgo ? persona : null;
    }

    // ============ Lógica por Nombres y Apellidos ============
    static async Task<List<ResultadoNombre>> BuscarDniPorNombre(string nombres, string apPat, string apMat)
{
    var resultados = new List<ResultadoNombre>();

    // Normalizar entradas
    nombres = Normalizar(nombres);
    apPat   = Normalizar(apPat);
    apMat   = Normalizar(apMat);

    using var client = new HttpClient();

    // Usa un solo referer estable; si cambia, prueba otros manualmente.
    var referer = "https://dniperu.com/buscar-dni-por-nombres-y-apellidos/";

    // 1) Intentar nonce dinámico para las dos acciones posibles; si falla, usar fallback.
    string? nonce = await ObtenerNonceAsync(client, referer, "buscar_dni");
    if (string.IsNullOrEmpty(nonce))
        nonce = await ObtenerNonceAsync(client, referer, "buscar_nombres");
    if (string.IsNullOrEmpty(nonce))
    {
        //Console.WriteLine("No se pudo obtener el token de seguridad (nonce) de la página. Usando fallback local.");
        nonce = DEFAULT_SECURITY_BUSCAR_DNI; // e8ba6ff50f
    }

    var endpoint = "https://dniperu.com/wp-admin/admin-ajax.php";

    // Variantes de action y payload que suelen usar
    var actions = new[] { "buscar_dni", "buscar_nombres" };

    List<Dictionary<string,string>> BuildPayloadVariants(string action, string n)
    {
        var list = new List<Dictionary<string,string>>();

        // Variante 1: nombres + apellidos (larga)
        list.Add(new Dictionary<string,string>
        {
            { "nombres", nombres },
            { "apellido_paterno", apPat },
            { "apellido_materno", apMat },
            { "company", "" },
            { "action", action },
            { "security", n }
        });

        // Variante 2: campos cortos
        list.Add(new Dictionary<string,string>
        {
            { "nombre", nombres },
            { "ap_paterno", apPat },
            { "ap_materno", apMat },
            { "company", "" },
            { "action", action },
            { "security", n }
        });

        // Variante 3: todo junto
        var combinado = string.Join(" ", Array.FindAll(new[] { nombres, apPat, apMat }, s => !string.IsNullOrWhiteSpace(s)));
        list.Add(new Dictionary<string,string>
        {
            { "nombres_apellidos", combinado },
            { "company", "" },
            { "action", action },
            { "security", n }
        });

        return list;
    }

    foreach (var action in actions)
    {
        var payloads = BuildPayloadVariants(action, nonce!);

        foreach (var payload in payloads)
        {
            client.DefaultRequestHeaders.Clear();
            client.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0");
            client.DefaultRequestHeaders.Add("Referer", referer);

            HttpResponseMessage resp;
            try
            {
                resp = await client.PostAsync(endpoint, new FormUrlEncodedContent(payload));
            }
            catch
            {
                continue; // si hay un fallo de red, probar siguiente variante
            }

            var body = await resp.Content.ReadAsStringAsync();

            // 1) Intento JSON (soporta data como array o data.resultados / data.items)
try
{
    var root = JObject.Parse(body);
    var success = root["success"]?.Value<bool>() ?? false;

    if (success)
    {
        JToken? data = root["data"];
        JArray? arr = null;

        // a) data es un array directamente
        if (data is JArray dj) arr = dj;

        // b) data.resultados (como tu debug)
        if (arr == null && data?["resultados"] is JArray r1) arr = r1;

        // c) data.items (otra variante común)
        if (arr == null && data?["items"] is JArray r2) arr = r2;

        if (arr != null)
        {
            foreach (var it in arr)
{
    // DNI puede venir como "dni" o "numero"
    var dniVal = it?["dni"]?.ToString()
              ?? it?["numero"]?.ToString()
              ?? "";

    // Partes del nombre (toma lo que haya, con nombres distintos a los del método)
    var nombresVal = it?["nombres"]?.ToString()
                   ?? it?["nombre"]?.ToString()
                   ?? "";
    var apPatVal   = it?["apellido_paterno"]?.ToString() ?? "";
    var apMatVal   = it?["apellido_materno"]?.ToString() ?? "";
    var juntosVal  = it?["nombres_apellidos"]?.ToString(); // por si ya viene unido

    // Armar nombre completo:
    string nombreCompleto;
    if (!string.IsNullOrWhiteSpace(juntosVal))
    {
        nombreCompleto = juntosVal.Trim();
    }
    else
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(nombresVal)) partes.Add(nombresVal.Trim());
        if (!string.IsNullOrWhiteSpace(apPatVal))   partes.Add(apPatVal.Trim());
        if (!string.IsNullOrWhiteSpace(apMatVal))   partes.Add(apMatVal.Trim());
        nombreCompleto = string.Join(" ", partes);
    }

    if (!string.IsNullOrWhiteSpace(dniVal))
        resultados.Add(new ResultadoNombre { Dni = dniVal.Trim(), Nombres = nombreCompleto });
}


            if (resultados.Count > 0) return resultados;
        }
    }
}
catch
{
    // No era JSON; seguimos al fallback HTML
}


            // 2) Fallback HTML → patrones comunes
            var rg = new Regex(@"Número de DNI:\s*(\d{8}).*?Nombres y Apellidos:\s*([^<\n\r]+)",
                               RegexOptions.Singleline | RegexOptions.IgnoreCase);
            foreach (Match x in rg.Matches(body))
            {
                var dni = x.Groups[1].Value.Trim();
                var nom = x.Groups[2].Value.Trim();
                if (!string.IsNullOrWhiteSpace(dni))
                    resultados.Add(new ResultadoNombre { Dni = dni, Nombres = nom });
            }
            if (resultados.Count > 0) return resultados;

            var rg2 = new Regex(@"Número de DNI:\s*(\d{8}).*?Nombres:\s*([^<\n\r]+)",
                                RegexOptions.Singleline | RegexOptions.IgnoreCase);
            foreach (Match x in rg2.Matches(body))
            {
                var dni = x.Groups[1].Value.Trim();
                var nom = x.Groups[2].Value.Trim();
                if (!string.IsNullOrWhiteSpace(dni))
                    resultados.Add(new ResultadoNombre { Dni = dni, Nombres = nom });
            }
            if (resultados.Count > 0) return resultados;

            // (Opcional) Debug corto si nada matchea:
            Console.WriteLine($"[DEBUG] action={action} body: {body.Substring(0, Math.Min(400, body.Length))}");
        }
    }

    return resultados;
}

}

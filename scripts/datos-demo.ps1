<#
    Datos de demostracion para Core Evolution (version PowerShell, para Windows).

    Rellena una instancia recien arrancada con una empresa, clientes, articulos,
    facturas repartidas por el anio, cobros (alguno parcial), gastos y una factura
    recurrente, para que el panel y los informes tengan contenido nada mas entrar.

    Uso (en PowerShell, dentro de la carpeta del proyecto):
        .\scripts\datos-demo.ps1                            # contra http://localhost:3400
        .\scripts\datos-demo.ps1 -BaseUrl http://localhost:8080

    No requiere instalar nada: usa Invoke-RestMethod, incluido en Windows.
    Pensado para una base de datos de desarrollo/demo, no para produccion.
#>
param([string]$BaseUrl = "http://localhost:3400")

$ErrorActionPreference = "Stop"
$BaseUrl = $BaseUrl.TrimEnd("/")
$script:token = $null

# Credenciales de la cuenta de demo (te serviran para entrar en la interfaz).
$Email = "demo@coreevolution.es"
$Nombre = "Dueno Demo"
$Pass = "Demo1234!"
# El resto del equipo: quien compra y quien aprueba lo que compra.
$Equipo = @(
    @{ Correo = "almacen@coreevolution.es"; Nombre = "Laura Gil"; Rol = "Almacen"; Permisos = @("compra.solicitar", "producto.leer", "inventario.gestionar") },
    @{ Correo = "compras@coreevolution.es"; Nombre = "Marta Ruiz"; Rol = "Compras"; Permisos = @("compra.gestionar", "gasto.gestionar", "producto.leer", "inventario.gestionar", "contabilidad.leer") },
    @{ Correo = "administracion@coreevolution.es"; Nombre = "Luis Prieto"; Rol = "Administracion"; Permisos = @("aprobacion.aprobar", "compra.leer", "gasto.gestionar", "factura.leer", "cliente.leer", "producto.leer",
        "contabilidad.gestionar", "cobro.registrar", "pago.registrar", "informe.leer", "recepcion.leer", "recepcion.gestionar", "recepcion.contabilizar") }
)

function Call {
    param([string]$Method, [string]$Path, $Body = $null, [bool]$Auth = $true)
    $headers = @{}
    if ($Auth -and $script:token) { $headers["Authorization"] = "Bearer $script:token" }
    $params = @{ Method = $Method; Uri = "$BaseUrl$Path"; Headers = $headers }
    if ($null -ne $Body) {
        # Un texto va tal cual: una lista de un solo elemento perderia sus corchetes al convertirla.
        $params.Body = if ($Body -is [string]) { $Body } else { $Body | ConvertTo-Json -Depth 6 }
        $params.ContentType = "application/json; charset=utf-8"
    }
    return Invoke-RestMethod @params
}

function Paso($msg) { Write-Host "  $msg" }

function Credenciales {
    Write-Host ("`n" + ("-" * 48))
    Write-Host "  Entra en:   $BaseUrl"
    Write-Host "  Usuario:    $Email"
    Write-Host "  Contrasena: $Pass"
    foreach ($m in $Equipo) { Write-Host "  $($m.Nombre) ($($m.Rol)): $($m.Correo), con la misma contrasena" }
    Write-Host ("-" * 48)
}

Write-Host "Core Evolution - sembrando datos de demo en $BaseUrl`n"

# Comprobacion de vida.
try { Call GET "/salud" -Auth $false | Out-Null }
catch {
    Write-Host "No se llega a la API en $BaseUrl. Esta arrancada? (docker compose up)"
    exit 1
}

# 1) Cuenta: registrar (o reutilizar si ya existe) e iniciar sesion.
Write-Host "Cuenta"
try {
    Call POST "/auth/registro" @{ email = $Email; nombre = $Nombre; contrasena = $Pass } -Auth $false | Out-Null
    Paso "usuario de demo creado"
} catch {
    Paso "el usuario de demo ya existia, reutilizandolo"
}
$login = Call POST "/auth/login" @{ email = $Email; contrasena = $Pass } -Auth $false
$script:token = $login.token
Paso "sesion iniciada"

# 2) Empresa: crear si no hay ninguna, y seleccionarla.
Write-Host "Empresa"
$empresas = Call GET "/empresas"
$creada = -not ($empresas -and $empresas.Count -gt 0)
if ($empresas -and $empresas.Count -gt 0) {
    $emp = $empresas[0]
    Paso "reutilizando la empresa existente"
} else {
    Call POST "/empresas" @{
        nif = "B44531218"; razonSocial = "Estudio Demo Core Evolution SL"
        calle = "Calle Mayor 1"; codigoPostal = "44600"
        poblacion = "Alcaniz"; provincia = "Teruel"
    } | Out-Null
    $emp = (Call GET "/empresas")[0]
    Paso "creada Estudio Demo Core Evolution SL"
}
$script:token = (Call POST "/empresas/$($emp.id)/seleccionar").token
if ($creada) {
    # Datos de cobro: cuenta de la empresa e identificador de acreedor SEPA (ES + control + sufijo 000 + NIF).
    $null = Call PUT "/empresas/actual/cobro" @{ iban = "ES20 0081 0200 2800 0123 4567"; identificadorAcreedor = "ES34000B44531218" }
    Paso "datos de cobro SEPA (identificador de acreedor ES34000B44531218)"

    # Las cuentas de la empresa: dos corrientes, con lo pactado con cada entidad, y una poliza de credito.
    $principio = "$((Get-Date).Year - 1)-01-01"
    $null = Call POST "/tesoreria/cuentas-bancarias" @{
        alias = "Sabadell operativa"; iban = "ES20 0081 0200 2800 0123 4567"; saldoInicial = 42000; fechaSaldoInicial = $principio
        oficina = "0200 Alcaniz"; gestor = "Pilar Monreal"; telefono = "978 830 100"; email = "empresas.alcaniz@sabadell.example"
        condiciones = @{ gastoRemesa = 6; gestionPorcentaje = 0.2; gestionMinimo = 0.6; descuentoLimite = 60000; descuentoInteres = 5.25
            descuentoDiasMinimos = 15; descuentoPorcentaje = 0.3; descuentoMinimo = 3; devolucionPorcentaje = 3; devolucionMinimo = 6
            transferencia = 0.45; ivaComisiones = 21 } }
    $null = Call POST "/tesoreria/cuentas-bancarias" @{
        alias = "CaixaBank pagos"; iban = "ES91 2100 0418 4502 0005 1332"; saldoInicial = 15000; fechaSaldoInicial = $principio; sufijoOrdenante = "001"; contratoConfirming = "CF-2026-0417"
        condiciones = @{ transferencia = 0.3 } }
    $null = Call POST "/tesoreria/cuentas-bancarias" @{
        alias = "Poliza Ibercaja"; iban = "ES17 2085 2066 6234 5678 9011"; tipo = "Credito"; fechaSaldoInicial = $principio
        condiciones = @{ creditoLimite = 30000; creditoVencimiento = "$((Get-Date).Year + 1)-06-30"; creditoInteres = 4.9; creditoNoDispuesto = 0.5 } }
    Paso "3 cuentas bancarias: dos corrientes y una poliza de credito"
}

# Si ya hay facturas, no volvemos a sembrar (evita duplicados al reejecutar).
$existentes = Call GET "/facturas"
if ($existentes -and $existentes.Count -gt 0) {
    Write-Host "`nLa empresa ya tiene facturas: no se vuelve a sembrar para no duplicar."
    Credenciales
    return
}

# 3) Formas de pago: el medio decide que va en una remesa de recibos, que se paga por transferencia o
#    confirming y con que metodo sale un cobro al contado en el cierre de caja.
Write-Host "Formas de pago"
$formas = @{}
$formas.efectivo = (Call POST "/formas-pago" @{ nombre = "Contado en efectivo"; medio = "Efectivo"; generaVencimiento = $false; diasVencimiento = 0; registrarPagoAutomatico = $true }).id
$formas.transferencia30 = (Call POST "/formas-pago" @{ nombre = "Transferencia a 30 dias"; medio = "Transferencia"; generaVencimiento = $true; diasVencimiento = 30; registrarPagoAutomatico = $false; nombreEnIdiomas = @{ en = "Bank transfer, 30 days"; fr = "Virement 30 jours" } }).id
$formas.recibo30 = (Call POST "/formas-pago" @{ nombre = "Recibo domiciliado a 30 dias"; medio = "Domiciliacion"; generaVencimiento = $true; diasVencimiento = 30; registrarPagoAutomatico = $false }).id
$formas.recibo306090 = (Call POST "/formas-pago" @{ nombre = "Recibo 30/60/90"; medio = "Domiciliacion"; uso = "Cobros"; generaVencimiento = $true; diasVencimiento = 30; numeroPlazos = 3; diasEntrePlazos = 30; registrarPagoAutomatico = $false }).id
$formas.anticipo = (Call POST "/formas-pago" @{ nombre = "30 % al pedido y 70 % a 60 dias"; medio = "Transferencia"; uso = "Cobros"; generaVencimiento = $true; diasVencimiento = 0; tramos = @(@{ dias = 0; porcentaje = 30 }, @{ dias = 60; porcentaje = 70 }); registrarPagoAutomatico = $false }).id
$formas.tarjeta = (Call POST "/formas-pago" @{ nombre = "Tarjeta (TPV)"; medio = "Tarjeta"; uso = "Cobros"; generaVencimiento = $false; diasVencimiento = 0; registrarPagoAutomatico = $true }).id
$formas.confirming90 = (Call POST "/formas-pago" @{ nombre = "Confirming a 90 dias"; medio = "Confirming"; uso = "Pagos"; generaVencimiento = $true; diasVencimiento = 90; registrarPagoAutomatico = $false }).id
$formas.pagare60 = (Call POST "/formas-pago" @{ nombre = "Pagare a 60 dias fin de mes"; medio = "Pagare"; uso = "Pagos"; generaVencimiento = $true; diasVencimiento = 60; finDeMes = $true; registrarPagoAutomatico = $false }).id
Paso "$($formas.Count) formas de pago (efectivo y tarjeta al contado, transferencia, recibos 30 y 30/60/90, anticipo 30 % + 70 %, confirming y pagare a fin de mes)"

# 4) Familias de articulos y comerciales. Las comisiones particulares de un comercial van por familia
#    (una regla de la familia vale para sus subfamilias) o por cliente; cada linea de factura guarda el %
#    que le toco al emitirla, asi que cambiar una regla no altera lo ya facturado.
Write-Host "Codigos de mercancia, familias y comerciales"
# Con ellos se declaran los articulos en Intrastat y en la aduana. Las camisetas, ademas de por kilos, por unidades.
$sep = " $([char]0x203A) "
$mercancias = @(
    @{ codigo = "49019900"; descripcion = "Libros, folletos e impresos similares, incluso en hojas sueltas${sep}Los demas${sep}Los demas" },
    @{ codigo = "48025620"; descripcion = "Papel y carton de los tipos utilizados para escribir, imprimir u otros fines graficos${sep}En hojas de formato A4" },
    @{ codigo = "48191000"; descripcion = "Cajas y demas envases de papel o carton${sep}Cajas de papel o carton corrugado" },
    @{ codigo = "61091000"; descripcion = "T-shirts y camisetas, de punto${sep}De algodon"; unidadSuplementaria = "p/st" },
    @{ codigo = "20091200"; descripcion = "Jugos de frutas u otros frutos o de hortalizas${sep}Jugo de naranja${sep}Sin congelar, de valor Brix inferior o igual a 20" })
foreach ($m in $mercancias) { $null = Call POST "/codigos-mercancia" $m }
# Mercancias peligrosas del ADR que se manejan. La lista entera se importa con la Tabla A que publica el Ministerio.
$peligrosas = @{
    pintura = (Call POST "/mercancias-peligrosas" @{ numeroOnu = "1263"; designacion = "PINTURA"; clase = "3"; codigoClasificacion = "F1"; grupoEmbalaje = "II"; etiquetas = "3"; categoriaTransporte = 2; codigoTunel = "D/E"
        cantidadLimitada = "5 L"; disposicionesEspeciales = "163 367 640D 650" }).id
    contaminante = (Call POST "/mercancias-peligrosas" @{ numeroOnu = "3082"; designacion = "SUSTANCIA LIQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P."; clase = "9"; codigoClasificacion = "M6"; grupoEmbalaje = "III"
        etiquetas = "9"; categoriaTransporte = 3; codigoTunel = "-"; cantidadLimitada = "5 L"; disposicionesEspeciales = "274 335 375 601" }).id }
$familias = @{}
# Los articulos nuevos toman de su familia lo que no traen (prefijo del codigo, clase, unidad, IVA, control de stock,
# margen objetivo...), y las subfamilias heredan lo que no fijan. "Merchandising" esta de baja.
$familias["servicios"] = (Call POST "/familias" @{ nombre = "Servicios profesionales"; codigo = "SERV"; clase = "Servicio"; controlarStock = $false; margenObjetivo = 40 }).id
$familias["consultoria"] = (Call POST "/familias" @{ nombre = "Consultoria"; codigo = "CONS"; padreId = $familias["servicios"]; prefijoArticulos = "CONS-"; unidad = "h"; margenObjetivo = 45 }).id
$familias["diseno"] = (Call POST "/familias" @{ nombre = "Diseno"; codigo = "DIS"; padreId = $familias["servicios"]; prefijoArticulos = "DIS-" }).id
$familias["formacion"] = (Call POST "/familias" @{ nombre = "Formacion"; codigo = "FORM"; clase = "Servicio"; controlarStock = $false; margenObjetivo = 40 }).id
$familias["libros"] = (Call POST "/familias" @{ nombre = "Libros y publicaciones"; codigo = "LIB"; codigoIvaDefecto = "IVA4"; prefijoArticulos = "LIB-"; clase = "Mercaderia"
    controlarStock = $true; margenObjetivo = 40; comisionVenta = 2; codigoIntrastat = "49019900"; paisOrigen = "ES"; observaciones = "Los precios los fija la editorial: el margen se negocia en la compra." }).id
$familias["merchandising"] = (Call POST "/familias" @{ nombre = "Merchandising"; codigo = "MERCH"; clase = "Mercaderia"; observaciones = "Se dejo de vender." }).id
$null = Call POST "/familias/$($familias['merchandising'])/baja"
# Caracteristicas: las que llevan los libros, en su orden (el idioma no puede faltar), y las que distinguen a una camiseta.
$caracteristicas = @{}
$caracteristicas["idioma"] = (Call POST "/caracteristicas" @{ nombre = "Idioma"; valores = @("Espanol", "Ingles", "Valenciano") }).id
$caracteristicas["encuadernacion"] = (Call POST "/caracteristicas" @{ nombre = "Encuadernacion"; valores = @("Rustica", "Tapa dura", "Grapado"); admiteValoresNuevos = $true }).id
$caracteristicas["paginas"] = (Call POST "/caracteristicas" @{ nombre = "Paginas"; tipo = "Numero"; decimales = 0; minimo = 1 }).id
$caracteristicas["papel"] = (Call POST "/caracteristicas" @{ nombre = "Gramaje del papel"; tipo = "Numero"; unidad = "g/m2"; decimales = 0; minimo = 40; maximo = 400 }).id
$caracteristicas["fsc"] = (Call POST "/caracteristicas" @{ nombre = "Papel certificado FSC"; tipo = "SiNo" }).id
$caracteristicas["edicion"] = (Call POST "/caracteristicas" @{ nombre = "Fecha de edicion"; tipo = "Fecha" }).id
$caracteristicas["talla"] = (Call POST "/caracteristicas" @{ nombre = "Talla"; valores = @("S", "M", "L", "XL") }).id
$caracteristicas["color"] = (Call POST "/caracteristicas" @{ nombre = "Color"; valores = @("Azul marino", "Blanco"); admiteValoresNuevos = $true }).id
$null = Call PUT "/familias/$($familias['libros'])" @{ caracteristicas = @("idioma", "encuadernacion", "paginas", "fsc", "edicion" | ForEach-Object { @{ caracteristicaId = $caracteristicas[$_]; obligatoria = ($_ -eq "idioma") } }) }
# Cuentas contables de la empresa: las subfamilias y los articulos heredan las de su familia, y los libros tienen una
# cuenta propia para lo que se vende a la Administracion. Las que no estan en el plan se dan de alta al contabilizar.
function Cuenta($uso, $cuenta, $tipo = $null) { @{ uso = $uso; tipoTercero = $tipo; cuenta = $cuenta } }
$null = Call PUT "/familias/$($familias['servicios'])/cuentas" @{ cuentas = @((Cuenta "Ventas" "705")) }
$null = Call PUT "/familias/$($familias['formacion'])/cuentas" @{ cuentas = @((Cuenta "Ventas" "70501")) }
# Centros de coste: lo de cada familia va al suyo en las facturas y gastos que no indican otro (las subfamilias lo heredan).
$centros = @{}
$centros["ADM"] = (Call POST "/centros-coste" @{ codigo = "ADM"; nombre = "Administracion" }).id
$centros["PRY"] = (Call POST "/centros-coste" @{ codigo = "PRY"; nombre = "Proyectos y servicios" }).id
$centros["PUB"] = (Call POST "/centros-coste" @{ codigo = "PUB"; nombre = "Publicaciones" }).id
$null = Call PUT "/familias/$($familias['servicios'])/cuentas" @{ centroCosteId = $centros["PRY"] }
$null = Call PUT "/familias/$($familias['formacion'])/cuentas" @{ centroCosteId = $centros["PRY"] }
$null = Call PUT "/familias/$($familias['libros'])/cuentas" @{ centroCosteId = $centros["PUB"] }
# Jefa de ventas, un vendedor que depende de ella y un agente externo que cobra por factura: su ficha de
# acreedor (comisionista, mismo NIF y mismo sujeto) es la que recibira sus facturas de comisiones. El agente
# gana la comision cuando el cliente paga (devengo al cobrar); los vendedores, al facturar.
$jefa = (Call POST "/comerciales" @{ nombre = "Lucia Ferrer Vidal"; nifFiscal = "44444444A"; tipo = "Vendedor"; email = "lucia.ferrer@empresa.example"; comisionPorcentaje = 2 }).id
$vendedor = (Call POST "/comerciales" @{ nombre = "Pablo Sanz Mora"; nifFiscal = "33333333P"; tipo = "Vendedor"; email = "pablo.sanz@empresa.example"; comisionPorcentaje = 4; responsableId = $jefa;
    comisiones = @(@{ familiaId = $familias["diseno"]; porcentaje = 6 }) }).id
$acreedorAgente = (Call POST "/proveedores" @{ nombre = "Agentes Comerciales Mediterraneo SL"; nifFiscal = "B46222220"; esAcreedor = $true; tipoAcreedor = "Comisionista";
    codigoIvaDefecto = "IVA21"; poblacion = "Valencia"; codigoPostal = "46004"; formaPagoDefectoId = $formas["transferencia30"] }).id
$agente = (Call POST "/comerciales" @{ nombre = "Agentes Comerciales Mediterraneo SL"; nifFiscal = "B46222220"; tipo = "Agente"; email = "pedidos@acmediterraneo.example";
    comisionPorcentaje = 5; proveedorId = $acreedorAgente; devengo = "AlCobrar"; calle = "Calle de Colon 12"; codigoPostal = "46004"; poblacion = "Valencia";
    comisiones = @(@{ familiaId = $familias["formacion"]; porcentaje = 8 }) }).id
Paso "$($mercancias.Count) codigos de mercancia, $($peligrosas.Count) mercancias peligrosas, 6 familias con lo que toman sus articulos nuevos (Consultoria y Diseno, subfamilias de Servicios profesionales; Libros, con su IVA del 4 %; una de baja) y 3 comerciales: jefa de ventas, vendedor que depende de ella y agente (comision al cobrar) con su ficha de acreedor comisionista"

# Tipos de cliente/proveedor: clasifican a los terceros para las reglas de contabilizacion, los cargos por
# defecto y los informes. "Profesional" vale para clientes y proveedores; Minorista queda desactivado (ya no
# se asigna, pero se conserva en quien lo lleve).
Write-Host "Tipos de cliente/proveedor"
$tipos = @{}
foreach ($t in @(
    @("EMP", "Empresa", "Cliente", "Sociedades con contrato de servicios."),
    @("PRO", "Profesional", "Ambos", "Autonomos y profesionales: sus facturas llevan retencion de IRPF."),
    @("MAY", "Mayorista", "Cliente", "Compra por volumen con tarifa de mayorista."),
    @("HOR", "Hosteleria", "Cliente", "Bares y restaurantes: cobro al contado y limite de riesgo prudente."),
    @("AAPP", "Administracion publica", "Cliente", "Factura electronica por FACe y pago a 30 dias."),
    @("SUM", "Suministros", "Proveedor", "Luz, agua y telefonia: su gasto va a la cuenta 628."),
    @("MIN", "Minorista", "Cliente", "Sin uso desde que se dejo la venta en tienda.")
)) {
    $tipos[$t[0]] = (Call POST "/tipos-tercero" @{ codigo = $t[0]; nombre = $t[1]; ambito = $t[2]; observaciones = $t[3] }).id
}
$null = Call PUT "/tipos-tercero/$($tipos['MIN'])" @{ activo = $false }
Paso "$($tipos.Count) tipos (uno para clientes y proveedores, uno desactivado)"
$null = Call PUT "/familias/$($familias['libros'])/cuentas" @{ cuentas = @(
    (Cuenta "Ventas" "700"), (Cuenta "Ventas" "70001" "Administracion publica"), (Cuenta "DevolucionVentas" "708"),
    (Cuenta "Compras" "600"), (Cuenta "DevolucionCompras" "608"), (Cuenta "Existencias" "300")) }
Paso "Cuentas contables de 3 familias: servicios (705), formacion (70501) y libros (700/600/300, sus devoluciones y otra para la Administracion), y 3 centros de coste: Administracion, y los de servicios y formacion, y de libros, por defecto"

# 5) Clientes, cada uno con su comercial habitual y su tipo (Bar La Plaza no tiene comercial).
Write-Host "Clientes"
$clientesDef = @(
    @{ nombre = "Consultoria Nebula SL"; nif = "B12345674"; email = "hola@nebula.example"; irpf = 0; forma = "recibo30"; comercial = $vendedor; tipo = "Empresa" },
    @{ nombre = "Marta Ruiz (autonoma)"; nif = "12345678Z"; email = "marta@ruizdiseno.example"; irpf = 15; forma = "transferencia30"; comercial = $vendedor; tipo = "Profesional" },
    @{ nombre = "Talleres Ebro SA"; nif = "A58818501"; email = "compras@talleresebro.example"; irpf = 0; forma = "recibo306090"; comercial = $agente; tipo = "Mayorista" },
    @{ nombre = "Bar La Plaza"; nif = "77889900D"; email = "laplaza@example.com"; irpf = 0; forma = "efectivo"; comercial = $null; tipo = "Hosteleria" },
    @{ nombre = "Ayuntamiento de Alcaniz"; nif = "P4400900I"; email = "registro@alcaniz.example"; irpf = 0; forma = "transferencia30"; comercial = $jefa; tipo = "Administracion publica" }
)
$clientes = @()
$sujetos = @()
foreach ($c in $clientesDef) {
    $r = Call POST "/clientes" @{ nombre = $c.nombre; nifFiscal = $c.nif; email = $c.email; porcentajeIrpfDefecto = $c.irpf; formaPagoDefectoId = $formas[$c.forma]; comercialId = $c.comercial; tipo = $c.tipo }
    $clientes += $r.id
    $sujetos += $r.sujetoId
}
Paso "$($clientes.Count) clientes"
# El bar pide que sus facturas digan el impuesto del plastico que ya se pago por los envases que no fabrica la empresa.
$null = Call PUT "/clientes/$($clientes[3])" @{ informarPlastico = $true }
# Comision particular del agente con Talleres Ebro (3 % en todo lo que se le facture), ademas de la de Formacion.
$null = Call PUT "/comerciales/$agente" @{ comisiones = @(@{ familiaId = $familias["formacion"]; porcentaje = 8 }, @{ clienteId = $clientes[2]; porcentaje = 3 }) }
Paso "comisiones particulares: Diseno 6 % (vendedor), Formacion 8 % y Talleres Ebro 3 % (agente)"
# Riesgo: limites de credito con el motivo de cada cambio y un aval bancario que respalda a Talleres Ebro.
$null = Call PUT "/clientes/$($clientes[0])/limite-riesgo" @{ limite = 20000; motivo = "Alta del cliente: contrato anual de consultoria" }
$null = Call PUT "/clientes/$($clientes[2])/limite-riesgo" @{ limite = 6000; motivo = "Alta del cliente" }
$null = Call PUT "/clientes/$($clientes[2])/limite-riesgo" @{ limite = 9000; motivo = "Amplia por volumen de pedidos con aval bancario" }
$null = Call PUT "/clientes/$($clientes[2])/avales" @{ avales = @(@{ entidad = "Banco Demo (aval bancario)"; importe = 5000; referencia = "AV-2026-014"; fechaVencimiento = "$((Get-Date).Year + 1)-12-31" }) }
$null = Call PUT "/clientes/$($clientes[3])/limite-riesgo" @{ limite = 600; motivo = "Hosteleria: limite prudente hasta tener historial de pagos" }
Paso "3 clientes con limite de riesgo, 1 con aval"
# Bancos: cuentas del sujeto; la predeterminada para cobros es la de domiciliacion de sus recibos.
if ($sujetos[0]) {
    $null = Call PUT "/sujetos/$($sujetos[0])/bancos" @{ cuentas = @(
        @{ iban = "ES91 2100 0418 4502 0005 1332"; predeterminadaCobros = $true; predeterminadaPagos = $true },
        @{ iban = "ES70 0049 1500 0105 1234 5678"; notas = "Cuenta para anticipos" }) }
}
if ($sujetos[2]) {
    $null = Call PUT "/sujetos/$($sujetos[2])/bancos" @{ cuentas = @(
        @{ iban = "ES43 3058 0099 0627 1234 5678"; titular = "Talleres Ebro SA"; predeterminadaCobros = $true; predeterminadaPagos = $true }) }
}
Paso "2 clientes con cuentas bancarias (entidad y BIC propuestos por el IBAN)"
# Mandatos SEPA de esta empresa: Nebula domicilia en CORE y Talleres Ebro, como empresa, en B2B.
# Sin referencia, cada uno toma la del NIF del deudor y un numero (B12345674-001).
$firma = "$((Get-Date).Year - 1)-11-10"
if ($sujetos[0]) {
    $null = Call POST "/sujetos/$($sujetos[0])/mandatos" @{ esquema = "Core"; tipo = "Recurrente"; fechaFirma = $firma }
}
if ($sujetos[2]) {
    $null = Call POST "/sujetos/$($sujetos[2])/mandatos" @{ esquema = "B2B"; tipo = "Recurrente"; fechaFirma = $firma; notas = "El cliente lo registro en su banco (B2B)." }
}
Paso "2 mandatos SEPA firmados (CORE y B2B)"
# Reparto: tres transportistas y tres rutas con sus dias. Transportes Bajo Aragon (carretera) lleva su flota
# frigorifica y sus conductores para la carta de porte y factura los portes con su ficha de acreedor (mismo NIF,
# mismo sujeto); Ebro Express es una agencia y el reparto propio va con la furgoneta de la casa. Bar La Plaza y el
# Ayuntamiento van en la ruta del Bajo Aragon por su ficha; Talleres Ebro, en la del Ebro, y su nave de Cuarte,
# como direccion de envio.
Write-Host "Reparto"
$acreedorTba = (Call POST "/proveedores" @{ nombre = "Transportes Bajo Aragon SL"; nifFiscal = "B44123453"; esAcreedor = $true; tipoAcreedor = "Transportista";
    codigoIvaDefecto = "IVA21"; codigoPostal = "44600"; poblacion = "Alcaniz"; formaPagoDefectoId = $formas["transferencia30"] }).id
$tbaFicha = (Call POST "/transportistas" @{ nombre = "Transportes Bajo Aragon SL"; codigo = "TBA"; nifFiscal = "B44123453"; tipo = "Carretera"; autorizacion = "MDP-4412345";
    telefono = "978 830 100"; email = "trafico@tbajoaragon.example"; proveedorId = $acreedorTba;
    calle = "Poligono Las Horcas, parcela 7"; codigoPostal = "44600"; poblacion = "Alcaniz";
    vehiculos = @(
        @{ matricula = "4521 KBD"; tipo = "Tractora"; marcaModelo = "Volvo FH 500"; taraKg = 8200; mmaKg = 18000; equipoAdr = $true },
        @{ matricula = "R-1837-BCF"; tipo = "Semirremolque"; marcaModelo = "Lamberet SR2"; taraKg = 8900; mmaKg = 36000; refrigerado = $true },
        @{ matricula = "7310 JHL"; tipo = "Rigido"; marcaModelo = "Iveco Eurocargo 120"; taraKg = 5600; mmaKg = 12000; refrigerado = $true; equipoAdr = $true });
    conductores = @(
        @{ nombre = "Javier Lahoz Pina"; documento = "12345678Z"; telefono = "629 410 220"; permiso = "C+E, CAP"; adrHasta = "$((Get-Date).Year + 2)-05-31" },
        @{ nombre = "Ion Popescu"; documento = "X1234567L"; telefono = "631 220 118"; permiso = "C, CAP" }) })
$tba = $tbaFicha.id
$ebx = (Call POST "/transportistas" @{ nombre = "Logistica Ebro Express SA"; codigo = "EBX"; nifFiscal = "A50123454"; tipo = "Agencia"; telefono = "976 500 200";
    email = "operaciones@ebroexpress.example"; calle = "Plataforma Logistica PLAZA, calle Osca 4"; codigoPostal = "50197"; poblacion = "Zaragoza" }).id
$null = Call POST "/transportistas" @{ nombre = "Reparto propio"; codigo = "PROPIO"; tipo = "Propio";
    vehiculos = @(@{ matricula = "2468 LMN"; tipo = "Furgoneta"; marcaModelo = "Renault Master"; taraKg = 2100; mmaKg = 3500 });
    conductores = @(@{ nombre = "Andres Gil Blasco"; documento = "87654321X"; telefono = "650 300 400"; permiso = "B" }) }
$rutaBa = (Call POST "/zonas-reparto" @{ nombre = "Ruta Bajo Aragon"; codigo = "R1"; diasReparto = @(1, 3, 5); orden = 1; transportistaId = $tba;
    observaciones = "Salida a las 7:30 desde el muelle 2. Avisar al cliente la vispera." }).id
$rutaEbro = (Call POST "/zonas-reparto" @{ nombre = "Ruta Valle del Ebro"; codigo = "R2"; diasReparto = @(2, 4); orden = 2; transportistaId = $ebx;
    observaciones = "Carga completa antes de las 8:00; entregas por la manana." }).id
$null = Call POST "/zonas-reparto" @{ nombre = "Recogida en almacen"; codigo = "REC"; orden = 9; observaciones = "El cliente recoge en nuestro almacen de 8:00 a 14:00." }
foreach ($i in 3, 4) { $null = Call PUT "/clientes/$($clientes[$i])" @{ zonaRepartoId = $rutaBa } }
$null = Call PUT "/clientes/$($clientes[2])" @{ zonaRepartoId = $rutaEbro }
if ($sujetos[2]) {
    $null = Call PUT "/sujetos/$($sujetos[2])/contactabilidad" @{ telefono = "976 123 456"; direcciones = @(@{
        uso = "Envio"; nombre = "Nave de Cuarte"; calle = "Poligono Valdeconsejo, nave 14"; codigoPostal = "50410"; poblacion = "Cuarte de Huerva";
        provincia = "Zaragoza"; pais = "ES"; predeterminada = $true; contacto = "Jefe de almacen"; telefono = "976 503 040";
        observaciones = "Descarga de 8:00 a 13:00 por el muelle trasero."; zonaRepartoId = $rutaEbro }) }
}
# Domicilio y contacto de cada cliente: telefonos, web, emails por uso y personas de contacto (salen en sus
# fichas, en el listado de terceros y en su detalle imprimible).
$contactoClientes = @(
    @{ calle = "Calle de Colon 24, 3o B"; cp = "46004"; poblacion = "Valencia"; provincia = "Valencia"; contacto = @{ telefono = "963 512 400"; web = "www.nebula.example";
        comunicaciones = @{ estado = "Acepta"; fecha = "2025-03-12"; origen = "Formulario de la web" };
        emails = @(@{ email = "facturas@nebula.example"; uso = "Facturas"; descripcion = "Administracion" });
        contactos = @(@{ nombre = "Elena Navarro Gil"; cargo = "Directora financiera"; telefono = "963 512 401"; email = "elena.navarro@nebula.example"; principal = $true },
            @{ nombre = "Sergio Marti"; cargo = "Responsable de proyectos"; movil = "655 210 330" }) } },
    @{ calle = "Calle Mayor 8"; cp = "44600"; poblacion = "Alcaniz"; provincia = "Teruel"; contacto = @{ movil = "676 120 450"; comunicaciones = @{ estado = "Rechaza"; fecha = "2025-06-02"; origen = "Lo pidio por telefono" } } },
    @{ calle = "Avenida de Navarra 120"; cp = "50011"; poblacion = "Zaragoza"; provincia = "Zaragoza"; contacto = @{ telefono = "976 123 456"; fax = "976 123 459"; web = "www.talleresebro.example";
        comunicaciones = @{ estado = "Acepta"; fecha = "2024-11-20"; origen = "Clausula del contrato de suministro" };
        emails = @(@{ email = "administracion@talleresebro.example"; uso = "Facturas" }, @{ email = "compras@talleresebro.example"; uso = "Pedidos" });
        contactos = @(@{ nombre = "Jorge Lahoz Ibanez"; cargo = "Jefe de compras"; departamento = "Compras"; telefono = "976 123 457"; email = "jorge.lahoz@talleresebro.example"; principal = $true }) } },
    @{ calle = "Plaza de Espana 3"; cp = "44600"; poblacion = "Alcaniz"; provincia = "Teruel"; contacto = @{ telefono = "978 870 112"; movil = "609 455 210";
        contactos = @(@{ nombre = "Pilar Gimeno"; cargo = "Encargada"; movil = "609 455 210"; principal = $true }) } },
    @{ calle = "Plaza de Espana 1"; cp = "44600"; poblacion = "Alcaniz"; provincia = "Teruel"; contacto = @{ telefono = "978 870 565"; web = "www.alcaniz.example";
        contactos = @(@{ nombre = "Ana Belen Royo"; cargo = "Interventora"; departamento = "Intervencion"; telefono = "978 870 566"; email = "intervencion@alcaniz.example"; principal = $true }) } }
)
for ($i = 0; $i -lt $contactoClientes.Count; $i++) {
    $d = $contactoClientes[$i]
    $null = Call PUT "/clientes/$($clientes[$i])" @{ calle = $d.calle; codigoPostal = $d.cp; poblacion = $d.poblacion; provincia = $d.provincia }
    if ($sujetos[$i]) { $null = Call PUT "/sujetos/$($sujetos[$i])/contactabilidad" $d.contacto }
}
Paso "domicilio, telefonos, emails por uso y personas de contacto de los 5 clientes; 2 aceptan publicidad por email y 1 no"
Paso "3 transportistas (carretera con flota frigorifica, conductores y acreedor de portes; agencia; medios propios) y 3 rutas de reparto (L-X-V, M-J y recogida); 3 clientes en ruta y 1 nave de envio"
# Cartas de porte (documento de control): a la nave de Talleres Ebro con la tractora, el semirremolque y el conductor
# de la ficha de TBA; por agencia al Ayuntamiento; una con transportista escrito a mano a la que le faltan datos, y
# una anulada. La primera tiene emitido su DeCA y despues cambio el muelle de descarga. La direccion de descarga es de
# ejemplo: en una instalacion de verdad se pone la suya en Parametros > Ajustes > Transporte.
$null = Call PUT "/parametros/ajustes" '[{"clave":"transporte.direccion_deca","ambito":"empresa","valor":"https://erp.demo.example"}]'
$vehiculoTba = @{}; foreach ($v in $tbaFicha.vehiculos) { $vehiculoTba[$v.matricula] = $v.id }
$conductorTba = @{}; foreach ($c in $tbaFicha.conductores) { $conductorTba[$c.nombre] = $c.id }
$hoy = (Get-Date).ToString("yyyy-MM-dd")
$conDeca = Call POST "/cartas-porte" @{ destinatarioClienteId = $clientes[2]; transportistaId = $tba; vehiculoId = $vehiculoTba["4521KBD"];
    remolqueId = $vehiculoTba["R1837BCF"]; conductorId = $conductorTba["Javier Lahoz Pina"]; fechaCarga = $hoy; portes = "Pagados";
    observaciones = "Descarga por el muelle trasero de 8:00 a 13:00. Avisar al jefe de almacen.";
    lineas = @(
        @{ descripcion = "Stand modular para feria (paneles y estructura)"; bultos = 12; pesoKg = 840; embalaje = "Pale"; lote = "FER-2026-04" },
        @{ descripcion = "Material promocional impreso"; bultos = 20; pesoKg = 262.5; embalaje = "Caja" }) }
$null = Call POST "/cartas-porte/$($conDeca.id)/deca"
$null = Call PUT "/cartas-porte/$($conDeca.id)" @{ observaciones = "Descarga por el muelle 3 de 8:00 a 13:00. Avisar al jefe de almacen.";
    motivoCambio = "El muelle trasero esta en obras." }
$null = Call POST "/cartas-porte" @{ destinatarioClienteId = $clientes[4]; transportistaId = $ebx; fechaCarga = $hoy; portes = "Pagados";
    lugarDestino = "Plaza de Espana 1, 44600 Alcaniz (Teruel)";
    lineas = @(@{ descripcion = "Documentacion y material del curso de formacion"; bultos = 3; pesoKg = 45; embalaje = "Caja" }) }
$null = Call POST "/cartas-porte" @{ destinatarioClienteId = $clientes[3]; transportistaNombre = "Transportes Martin (autonomo)"; fechaCarga = $hoy;
    lineas = @(@{ descripcion = "Expositor de mostrador"; bultos = 1; pesoKg = 18; embalaje = "Caja" }) }
$anulada = Call POST "/cartas-porte" @{ destinatarioClienteId = $clientes[0]; transportistaId = $ebx; fechaCarga = $hoy;
    lineas = @(@{ descripcion = "Equipos para el taller de consultoria"; bultos = 2; pesoKg = 30; embalaje = "Caja" }) }
$null = Call POST "/cartas-porte/$($anulada.id)/anular" @{ motivo = "El cliente recoge el material en nuestras oficinas." }
Paso "4 cartas de porte: con tractora, semirremolque y conductor de TBA y su DeCA emitido y modificado; por agencia; con datos pendientes; anulada"
# Condiciones de venta de la ficha: sus pedidos y facturas toman los portes y las observaciones.
$null = Call PUT "/clientes/$($clientes[2])" @{ portes = "Pagados"; observacionesDocumentos = "Entregar en el muelle de carga, de 8 a 14 h." }
# Un cliente potencial: se le hacen presupuestos, pero no pedidos ni facturas hasta quitarle la marca.
$null = Call POST "/clientes" @{ nombre = "Distribuciones Moncayo SL"; nifFiscal = "B12345609"; email = "info@moncayo.example"; esPotencial = $true; observaciones = "Conocido en la feria de Zaragoza. Pide precio del mantenimiento mensual." }
Paso "1 cliente potencial"
# Datos fiscales: el ayuntamiento es Administracion publica (Facturae por FACe, con sus tres codigos DIR3
# de ejemplo) y un cliente italiano va en regimen intracomunitario (sus facturas salen con INTRA, sin IVA).
$null = Call PUT "/clientes/$($clientes[4])" @{ esAdministracionPublica = $true; dir3OficinaContable = "L01440130"; dir3OrganoGestor = "L01440130"; dir3UnidadTramitadora = "L01440130" }
$null = Call POST "/clientes" @{ nombre = "Ortofrutta Milano SRL"; nifFiscal = "X1234567L"; nifIva = "IT12345678901"; calle = "Via Roma 1"; codigoPostal = "20121"; poblacion = "Milano"; pais = "IT"; email = "acquisti@ortofrutta.example"; regimenIva = "Intracomunitario"; incoterm = "FCA" }
Paso "1 cliente intracomunitario y 1 Administracion publica"

# Fabricantes y marcas de los articulos. Uno de fuera de la UE, sin su responsable en ella: la ficha avisa de que falta.
Write-Host "Marcas y fabricantes"
$fabricantes = @{}
foreach ($f in @(
    @{ nombre = "Graficas Levante"; nif = "B03115508"; direccion = "Calle de la Imprenta 14"; codigoPostal = "03008"; poblacion = "Alicante"; pais = "ES"; telefono = "965 100 200"; email = "produccion@graficaslevante.example"; web = "www.graficaslevante.example" },
    @{ nombre = "Papelera del Ebro"; direccion = "Poligono Malpica, calle F 12"; codigoPostal = "50016"; poblacion = "Zaragoza"; pais = "ES"; email = "calidad@papeleraebro.example" },
    @{ nombre = "Anatolia Textil"; direccion = "Sanayi Caddesi 12"; codigoPostal = "16140"; poblacion = "Bursa"; pais = "TR"; email = "export@anatoliatextil.example"; observaciones = "Pedir el certificado de composicion con cada partida." }
)) { $fabricantes[$f.nombre] = (Call POST "/fabricantes" $f).id }
foreach ($m in @(
    @{ nombre = "Ediciones Levante"; fabricanteId = $fabricantes["Graficas Levante"]; propia = $true; web = "www.edicioneslevante.example" },
    @{ nombre = "Folia"; sinonimos = "Folia Papel, Papeles Folia"; fabricanteId = $fabricantes["Papelera del Ebro"] },
    @{ nombre = "Basica"; fabricanteId = $fabricantes["Anatolia Textil"] }
)) { $null = Call POST "/marcas" $m }

# 6) Articulos, con su familia (la que decide la comision de cada linea). El fabricante lo toman de su marca.
Write-Host "Articulos"
$articulos = @(
    @{ n = "Hora de consultoria"; ref = "CONS-H"; p = 60; iva = "IVA21"; fam = "consultoria" },
    @{ n = "Diseno de marca"; ref = "DIS-MARCA"; p = 900; iva = "IVA21"; fam = "diseno" },
    @{ n = "Mantenimiento mensual"; ref = "MANT-MES"; p = 150; iva = "IVA21"; fam = "servicios" },
    @{ n = "Curso de formacion"; ref = "CURSO"; p = 300; iva = "IVA21"; fam = "formacion" },
    @{ n = "Libro tecnico"; ref = "LIBRO"; p = 24; iva = $null; fam = "libros" },
    @{ n = "Menu del dia"; ref = "MENU"; p = 13; iva = "IVA10"; fam = $null }
)
$productos = @{}
foreach ($a in $articulos) {
    $familiaId = $null
    if ($a.fam) { $familiaId = $familias[$a.fam] }
    # Precio de compra ~55% del de venta (para que el informe de beneficio muestre margen).
    $productos[$a.ref] = (Call POST "/productos" @{ nombre = $a.n; referencia = $a.ref; precioUnitario = $a.p; precioCompra = [math]::Round($a.p * 0.55, 2); codigoIva = $a.iva; clase = $(if ($a.ref -eq "LIBRO") { "Mercaderia" } else { "Servicio" }); familiaId = $familiaId }).id
}
# Fichas con mas datos: descripciones, alias de busqueda, logistica y stock (PUT solo cambia lo que se manda).
$null = Call PUT "/productos/$($productos['CONS-H'])" @{ descripcionCorta = "Hora consultoria"; alias = "asesoria"; unidad = "h"; seCompra = $false; descripcion = "Hora de consultoria de un tecnico senior, presencial o en remoto. Desplazamiento aparte."; observaciones = "Facturar por medias horas." }
$null = Call PUT "/productos/$($productos['LIBRO'])" @{ descripcionCorta = "Libro tecnico"; alias = "manual"; codigoBarras = "9788412345674"; marca = "Ediciones Levante"; pesoNeto = 0.62; pesoBruto = 0.7; alto = 24; ancho = 17; fondo = 2.5; paisOrigen = "ES"; codigoIntrastat = "49019900"; controlarStock = $true; nombreEnIdiomas = @{ en = "Technical book"; fr = "Livre technique" } }
$null = Call POST "/productos/$($productos['LIBRO'])/stock" @{ tipo = "Entrada"; cantidad = 120; motivo = "Primera edicion" }
$null = Call PUT "/productos/$($productos['LIBRO'])/niveles-stock" @{ minimo = 20; maximo = 150; plazoEntregaDias = 10; stockSeguridad = 5 }
# Uno con sus envases: se vende por paquetes, se compra por cajas de 5 y llega en pales de 40 cajas. El paquete lleva su
# EAN-13 y la caja su DUN-14. Esta por debajo del minimo: la reposicion propone pedirlo en cajas a la papeleria.
$papel = (Call POST "/productos" @{ nombre = "Papel A4 80 g"; referencia = "PAPEL-A4"; clase = "Mercaderia"; precioUnitario = 5.2; precioCompra = 3.1; codigoIva = "IVA21"
    descripcionCorta = "Papel A4 500 h"; alias = "folios, resma"; unidad = "paquete"; unidadCompra = "caja"; pesoNeto = 2.5; pesoBruto = 2.53; marca = "Folia"; codigoIntrastat = "48025620"; paisOrigen = "PT"
    unidades = @(@{ unidad = "caja"; cantidad = 5; tara = 0.35 }, @{ unidad = "palet"; cantidad = 40; enUnidad = "caja"; tara = 22 })
    codigosBarras = @(@{ codigo = "8412345671012"; principal = $true }, @{ codigo = "18412345671019"; unidad = "caja" })
    controlarStock = $true }).id
# Lo que habia al empezar el ano: con su fecha, el kardex, la rotacion y lo que valian las existencias a un dia tienen sentido.
$general = @(Call GET "/inventario/almacenes")[0].id
function Habia($articulo, $cantidad) {
    $null = Call POST "/inventario/entrada" @{ productoId = $articulo; almacenId = $general; cantidad = $cantidad; motivo = "Existencias iniciales"; fecha = "$((Get-Date).Year)-01-01" }
}
Habia $papel 12
$null = Call PUT "/productos/$papel/niveles-stock" @{ minimo = 25; maximo = 100; plazoEntregaDias = 2; stockSeguridad = 15 }
# Con solo el nombre y los precios: el codigo (LIB-0001), el IVA, la clase, el control de stock, el codigo de mercancia y el
# pais salen de su familia. Su margen queda por debajo del objetivo de la familia.
$cuaderno = (Call POST "/productos" @{ nombre = "Cuaderno de ejercicios"; precioUnitario = 9; precioCompra = 6.5; familiaId = $familias["libros"]; marca = "Ediciones Levante" }).id
# Valores de las caracteristicas, con su fecha: el libro paso de rustica a tapa dura y queda en su historico.
function PonerValores($articulo, $desde, $v) {
    $null = Call PUT "/productos/$articulo/caracteristicas" @{ desde = $desde; valores = @($v.GetEnumerator() | ForEach-Object { @{ caracteristicaId = $caracteristicas[$_.Key]; valor = $_.Value } }) }
}
PonerValores $productos["LIBRO"] "2025-02-03" @{ idioma = "Espanol"; encuadernacion = "Rustica"; paginas = "312"; fsc = "Si"; edicion = "2025-01-20" }
PonerValores $productos["LIBRO"] "2026-01-12" @{ encuadernacion = "Tapa dura"; paginas = "328"; edicion = "2026-01-08" }
PonerValores $cuaderno "2025-09-01" @{ idioma = "Espanol"; encuadernacion = "Grapado"; paginas = "64"; fsc = "No" }
PonerValores $papel "2025-01-01" @{ papel = "80"; fsc = "Si" }
# Un articulo con variantes: una por cada combinacion de talla y color, con su codigo (CAMISETA-0001...).
$camiseta = (Call POST "/productos" @{ nombre = "Camiseta de formacion"; referencia = "CAMISETA"; clase = "Mercaderia"; precioUnitario = 12; precioCompra = 5.4; codigoIva = "IVA21"; controlarStock = $true; marca = "Basica"; codigoIntrastat = "61091000"; paisOrigen = "TR"; pesoNeto = 0.16 }).id
$variantes = @((Call POST "/productos/$camiseta/variantes/combinar" @{ ejes = @(
    @{ caracteristicaId = $caracteristicas["talla"]; valores = @("S", "M", "L") }, @{ caracteristicaId = $caracteristicas["color"]; valores = @("Azul marino", "Blanco") }) }).creadas)
for ($i = 0; $i -lt $variantes.Count; $i++) { Habia $variantes[$i].id (10 + 5 * ($i % 3)) }
# Un envase que solo se compra (sin peso ni origen: sale en "Articulos incompletos"), un lote compuesto y un articulo de baja. Sin codigo, toman el siguiente numero.
$caja = (Call POST "/productos" @{ nombre = "Caja de carton 40x30x20"; clase = "Envase"; precioUnitario = 0; precioCompra = 0.85; codigoIva = "IVA21"; seVende = $false; codigoIntrastat = "48191000" }).id
$lote = $productos["LOTE-FORM"] = (Call POST "/productos" @{ nombre = "Lote de formacion"; referencia = "LOTE-FORM"; clase = "ProductoTerminado"; precioUnitario = 65; precioCompra = 27.25; codigoIva = "IVA21"; seCompra = $false; descripcion = "Dos ejemplares del libro tecnico en su caja." }).id
$null = Call PUT "/productos/$papel/cuentas" @{ cuentas = @((Cuenta "Ventas" "700"), (Cuenta "Compras" "600"), (Cuenta "Existencias" "328"), (Cuenta "Consumo" "62900001")) }
$null = Call PUT "/productos/$caja/cuentas" @{ cuentas = @((Cuenta "Compras" "602")) }
# El lote se prepara y se guarda: de cada 20 cajas se rompe una, y su coste sale de lo que lleva.
$null = Call PUT "/productos/$lote/composicion" @{ tipo = "Fabricacion"; costeSegunComponentes = $true; componentes = @(
    @{ componenteId = $productos['LIBRO']; cantidad = 2 }, @{ componenteId = $caja; cantidad = 1; merma = 5 }) }
# Un kit: se vende como uno, un 10 % mas barato que por separado, y salen del almacen sus componentes.
$pack = $productos["PACK-BIENV"] = (Call POST "/productos" @{ nombre = "Pack de bienvenida"; referencia = "PACK-BIENV"; clase = "Mercaderia"; precioUnitario = 0; codigoIva = "IVA21"; seCompra = $false; descripcion = "Libro tecnico, camiseta blanca de la talla M y su caja." }).id
$blanca = ($variantes | Where-Object { $_.variante -like "*M*" -and $_.variante -like "*Blanco*" } | Select-Object -First 1).id
$null = Call PUT "/productos/$pack/composicion" @{ tipo = "Kit"; precioSegunComponentes = $true; ajustePrecio = -10; desglosarEnDocumentos = $true; componentes = @(
    @{ componenteId = $productos['LIBRO']; cantidad = 1 }, @{ componenteId = $blanca; cantidad = 1 }, @{ componenteId = $caja; cantidad = 1 }) }
$antiguo = (Call POST "/productos" @{ nombre = "Mantenimiento trimestral"; referencia = "MANT-TRI"; clase = "Servicio"; precioUnitario = 400; codigoIva = "IVA21"; observaciones = "Sustituido por el mantenimiento mensual." }).id
$null = Call POST "/productos/$antiguo/baja"
# Mercancia peligrosa: el esmalte va en cantidad limitada, en cajas de 4 botes; el fungicida en garrafas de 20 litros cumple el
# ADR entero, y al de 5 litros le falta decir que contiene y cuanto (sale en "Articulos peligrosos").
$esmalte = (Call POST "/productos" @{ nombre = "Esmalte sintetico blanco 4 l"; referencia = "ESMALTE-4L"; clase = "Mercaderia"; precioUnitario = 38; precioCompra = 21.5; codigoIva = "IVA21"; unidad = "bote"
    pesoNeto = 5; pesoBruto = 5.4; alto = 19; ancho = 18; fondo = 18; unidades = @(@{ unidad = "caja"; cantidad = 4; tara = 0.45; volumen = 27.4 }); unidadBulto = "caja"; controlarStock = $true
    mercanciaPeligrosaId = $peligrosas.pintura; adrRegimen = "CantidadLimitada"; adrCantidad = 4 }).id
$fungicida = (Call POST "/productos" @{ nombre = "Fungicida de cobre 20 l"; referencia = "FUNG-20L"; clase = "Mercaderia"; precioUnitario = 96; precioCompra = 61; codigoIva = "IVA10"; unidad = "garrafa"
    pesoNeto = 25.6; pesoBruto = 26.7; volumen = 24.5; unidades = @(@{ unidad = "palet"; cantidad = 32; tara = 22; volumen = 1150 }); controlarStock = $true
    mercanciaPeligrosaId = $peligrosas.contaminante; adrRegimen = "Completo"; adrNombreTecnico = "oxicloruro de cobre"; adrCantidad = 20 }).id
Habia $esmalte 40
Habia $fungicida 64
$null = Call POST "/productos" @{ nombre = "Fungicida de cobre 5 l"; referencia = "FUNG-5L"; clase = "Mercaderia"; precioUnitario = 29; precioCompra = 18.2; codigoIva = "IVA10"; unidad = "garrafa"
    mercanciaPeligrosaId = $peligrosas.contaminante }
# Con plastico: la tarrina la fabrica la empresa, y al facturarla se anade el impuesto de los envases por lo que no es reciclado; el
# film se compra, asi que ya lo pago quien lo vendio.
$productos["TARRINA"] = (Call POST "/productos" @{ nombre = "Tarrina de plastico 500 ml"; referencia = "TARRINA-500"; clase = "ProductoTerminado"; precioUnitario = 0.16; precioCompra = 0.07; codigoIva = "IVA21"; pesoNeto = 0.018; controlarStock = $true
    plastico = @{ clave = "Envase"; kg = 0.018; kgReciclado = 0.0054; regimen = "Sujeto"; certificado = "UNE-EN 15343, certificado 2026/0148"; fabricado = $true } }).id
$film = (Call POST "/productos" @{ nombre = "Film estirable 500 mm"; referencia = "FILM-500"; clase = "Envase"; precioUnitario = 9.8; precioCompra = 6.4; codigoIva = "IVA21"; unidad = "bobina"; pesoNeto = 2.4; pesoBruto = 2.6
    controlarStock = $true; plastico = @{ clave = "Envase"; kg = 2.4; regimen = "Sujeto"; fabricado = $false } }).id
$bandeja = (Call POST "/productos" @{ nombre = "Bandeja para fruta"; referencia = "BANDEJA-F"; clase = "Envase"; precioUnitario = 0.11; precioCompra = 0.05; codigoIva = "IVA21"; pesoNeto = 0.012
    controlarStock = $true; plastico = @{ clave = "Envase"; kg = 0.012; regimen = "Sujeto"; fabricado = $false } }).id
Habia $film 60
Habia $bandeja 5000
# Lo que se fabrica entra en el almacen el dia en que se fabrica: de ahi sale la contabilidad de los envases.
$planta = @(Call GET "/inventario/almacenes")[0].id
$dia = (Get-Date).Date
foreach ($p in @(@(1, 10, 12000, "OF-0107"), @(7, 2, 8000, "OF-0318"))) {
    $fabricado = Get-Date -Year $dia.Year -Month $p[0] -Day $p[1]
    if ($fabricado -gt $dia) { $fabricado = $dia }
    $null = Call POST "/inventario/entrada" @{ productoId = $productos["TARRINA"]; almacenId = $planta; cantidad = $p[2]; motivo = "Produccion"; referencia = $p[3]; fecha = $fabricado.ToString("yyyy-MM-dd") }
}
# Papel que gasta la propia oficina: sale del almacen a su coste, para su centro de coste.
$sitio = (Call GET "/inventario/stock/producto/$papel")[0]
$null = Call POST "/inventario/consumo" @{ productoId = $papel; almacenId = $sitio.almacenId; ubicacionId = $sitio.ubicacionId; lote = $sitio.lote; cantidad = 2; centroCosteId = $centros["ADM"]; motivo = "Papel para la oficina" }
Paso "18 articulos: servicios, mercaderia con stock, uno con todo lo de su familia, una camiseta con 6 variantes de talla y color, papel por paquetes, cajas y pales con sus codigos de barras, envase que no se vende, lote compuesto, tres que son mercancia peligrosa, tres con plastico y uno de baja (papel y cajas, con sus cuentas contables), los libros con sus caracteristicas y su historico, y un consumo interno"

$anio = (Get-Date).Year
$mesActual = (Get-Date).Month

# 6b) Tarifas de venta: la de por defecto, con el IVA incluido, una oferta este mes y la subida de enero; la de mayorista, por cajas y por
#     cantidad, con descuento en los libros y en todo lo demas, y sus precios del anio que viene ya puestos; y otra en dolares.
Write-Host "Tarifas"
$inicioMes = Get-Date -Year $anio -Month $mesActual -Day 1
function PonerPrecios($tarifa, $linea, $precios) { $null = Call PUT "/tarifas/$tarifa/precios" ($linea + @{ precios = @($precios) }) }
$pvp = (Call POST "/tarifas" @{ codigo = "PVP"; nombre = "Venta al publico"; descripcion = "Precios de tienda, con el IVA incluido."; esDefecto = $true; preciosConIva = $true }).id
PonerPrecios $pvp @{ productoId = $camiseta } @(@{ precio = 14.95 })
PonerPrecios $pvp @{ productoId = $productos["LIBRO"] } @(@{ precio = 24.95 }, @{ precio = 24.95; descuento = 15; desde = $inicioMes.ToString("yyyy-MM-dd"); hasta = $inicioMes.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd") })
$null = Call POST "/tarifas/$pvp/calcular" @{ partida = "Suyo"; modo = "Porcentaje"; valor = 3; desde = "$($anio + 1)-01-01"; multiplo = 1; menos = 0.05; haciaArriba = $true; previsualizar = $false }
$mayorista = (Call POST "/tarifas" @{ codigo = "MAY"; nombre = "Mayorista"; descripcion = "Clientes que compran por volumen."; permiteCambiarPrecio = $false }).id
PonerPrecios $mayorista @{} @(@{ descuento = 5 })
PonerPrecios $mayorista @{ familiaId = $familias["libros"] } @(@{ descuento = 12 }, @{ descuento = 15; cantidadDesde = 25 })
PonerPrecios $mayorista @{ productoId = $papel; unidad = "caja" } @(@{ precio = 24 }, @{ precio = 22.5; cantidadDesde = 10 }, @{ precio = 21; cantidadDesde = 40 },
    @{ precio = 24.8; desde = "$($anio + 1)-01-01" }, @{ precio = 23.25; cantidadDesde = 10; desde = "$($anio + 1)-01-01" })
foreach ($c in @(@("USD", 1.087, 1.0925), @("GBP", 0.8405, 0.8462))) {
    $null = Call POST "/tipos-cambio" @{ divisa = $c[0]; fecha = "$anio-01-01"; porEuro = $c[1] }
    $null = Call POST "/tipos-cambio" @{ divisa = $c[0]; fecha = $inicioMes.ToString("yyyy-MM-dd"); porEuro = $c[2] }
}
$exportacion = (Call POST "/tarifas" @{ codigo = "USD"; nombre = "Exportacion"; descripcion = "Ventas en dolares."; divisa = "USD" }).id
PonerPrecios $exportacion @{ productoId = $productos["LIBRO"] } @(@{ precio = 27.5 })
$null = Call PUT "/clientes/$($clientes[2])" @{ tarifaId = $mayorista }
Paso "3 tarifas de venta: la de por defecto, con IVA, una oferta hasta fin de mes y un 3 % mas desde enero; mayorista, por cajas, tramos y familia, para Talleres Ebro; y en dolares"
# Precios especiales: los de Talleres Ebro se aplican antes que su tarifa (el papel, a un precio cerrado; en libros, un 3 % mas
# de descuento, que se suma al de mayorista). La hosteleria tiene un 4 % en todo.
$especiales = @{ clienteId = $clientes[2]; soloEmpresa = $false }
$null = Call PUT "/precios-especiales" ($especiales + @{ fechaInicio = "$anio-01-01"; fechaFin = "$($anio + 1)-12-31"; permiteCambiarPrecio = $false; notas = "Acuerdo ${anio}: precio del papel cerrado para dos anios." })
$null = Call PUT "/precios-especiales/precios" ($especiales + @{ productoId = $papel; unidad = "caja"; precios = @(@{ precio = 21.5 }, @{ precio = 20.25; cantidadDesde = 20 }) })
$null = Call PUT "/precios-especiales/precios" ($especiales + @{ familiaId = $familias["libros"]; precios = @(@{ descuento = 3 }) })
$null = Call PUT "/precios-especiales/precios" @{ tipoClienteId = $tipos["HOR"]; soloEmpresa = $false; precios = @(@{ descuento = 4 }) }
Paso "precios especiales: papel a precio cerrado y 3 % mas en libros para Talleres Ebro, y 4 % en todo para la hosteleria"
# Como llaman a los articulos: Talleres Ebro tiene su codigo para casi todo y cambia el del papel el anio que viene; la hosteleria,
# para la camiseta del uniforme.
$suyo = @{ clienteId = $clientes[2] }
$null = Call POST "/referencias-cliente" ($suyo + @{ productoId = $papel; codigo = "OF-00417"; nombre = "Papel A4 80 g, paquete"; codigoBarras = "8437000417002"; notas = "Su codigo va tambien en el albaran." })
$null = Call POST "/referencias-cliente" ($suyo + @{ productoId = $papel; codigo = "3010-0417"; nombre = "Papel A4 80 g, paquete"; desde = "$($anio + 1)-01-01" })
$null = Call POST "/referencias-cliente" ($suyo + @{ productoId = $productos["LIBRO"]; codigo = "FOR-0032" })
$null = Call POST "/referencias-cliente" ($suyo + @{ productoId = $productos["MANT-MES"]; codigo = "SRV-0005"; nombre = "Mantenimiento de equipos, mes" })
$null = Call POST "/referencias-cliente" @{ tipoClienteId = $tipos["HOR"]; productoId = $camiseta; codigo = "UNIF-01"; nombre = "Camiseta de uniforme" }
Paso "5 referencias de cliente: los codigos y nombres de Talleres Ebro, con uno que cambia en enero, y el de la hosteleria"

# 7) Facturas repartidas por el anio (para poblar informes y trimestres). Cada factura lleva el comercial
#    habitual del cliente y cada linea, el % de comision que le toca por su articulo.
Write-Host "Facturas"
# mes, dia, indiceCliente, descripcion, cantidad, precio, iva, irpf, diasVencimiento, articulo
$plan = @(
    @(1, 12, 0, "Consultoria enero", 20, 60, "IVA21", 0, 30, "CONS-H"),
    @(1, 28, 1, "Diseno de marca", 1, 900, "IVA21", 15, 15, "DIS-MARCA"),
    @(2, 10, 2, "Mantenimiento Q1", 3, 150, "IVA21", 0, 30, "MANT-MES"),
    @(2, 24, 3, "Tarrina de plastico 500 ml", 4000, 0.16, "IVA21", 0, 0, "TARRINA"),
    @(3, 5, 3, "Curso de formacion", 1, 300, "IVA21", 0, 0, "CURSO"),
    @(3, 22, 0, "Consultoria marzo", 12, 60, "IVA21", 0, 30, "CONS-H"),
    @(4, 8, 4, "Servicios abril", 25, 60, "IVA21", 0, 60, "CONS-H"),
    @(5, 15, 1, "Diseno folleto", 1, 450, "IVA21", 15, 30, "DIS-MARCA"),
    @(6, 3, 2, "Mantenimiento Q2", 3, 150, "IVA21", 0, 30, "MANT-MES"),
    @(6, 27, 3, "Menus evento", 40, 13, "IVA10", 0, 15, "MENU"),
    @(7, 9, 0, "Consultoria julio", 18, 60, "IVA21", 0, 30, "CONS-H"),
    @(7, 21, 3, "Tarrina de plastico 500 ml", 6000, 0.16, "IVA21", 0, 0, "TARRINA"),
    @(8, 4, 4, "Formacion equipo", 2, 300, "IVA21", 0, 30, "CURSO"),
    @(9, 1, 1, "Rediseno web", 1, 1200, "IVA21", 15, 30, "DIS-MARCA")
)
# Las del anio anterior, ya cobradas: con ellas los analisis tienen con que comparar.
$planAnterior = @(
    @(1, 14, 0, "Consultoria enero", 14, 55, "IVA21", 0, 30, "CONS-H"),
    @(2, 6, 2, "Mantenimiento Q1", 3, 140, "IVA21", 0, 30, "MANT-MES"),
    @(3, 11, 4, "Curso de formacion", 2, 280, "IVA21", 0, 30, "CURSO"),
    @(3, 25, 0, "Consultoria marzo", 16, 55, "IVA21", 0, 30, "CONS-H"),
    @(4, 9, 1, "Diseno de catalogo", 1, 1350, "IVA21", 15, 30, "DIS-MARCA"),
    @(5, 20, 4, "Servicios mayo", 12, 55, "IVA21", 0, 60, "CONS-H"),
    @(6, 4, 2, "Mantenimiento Q2", 3, 140, "IVA21", 0, 30, "MANT-MES"),
    @(6, 28, 3, "Menus evento", 55, 12, "IVA10", 0, 0, "MENU"),
    @(7, 10, 0, "Consultoria julio", 24, 55, "IVA21", 0, 30, "CONS-H"),
    @(9, 3, 1, "Diseno folleto", 1, 420, "IVA21", 15, 30, "DIS-MARCA"),
    @(10, 15, 3, "Curso de formacion", 1, 280, "IVA21", 0, 0, "CURSO"),
    @(11, 5, 0, "Consultoria noviembre", 10, 55, "IVA21", 0, 30, "CONS-H"),
    @(12, 2, 4, "Servicios diciembre", 18, 55, "IVA21", 0, 15, "CONS-H")
)
foreach ($f in $planAnterior) {
    $precio = if ($f[2] -eq 2) { $null } else { $f[5] }
    $r = Call POST "/facturas" @{
        clienteId = $clientes[$f[2]]
        diasVencimiento = $f[8]
        fechaEmision = "{0:D4}-{1:D2}-{2:D2}" -f ($anio - 1), $f[0], $f[1]
        porcentajeIrpf = $f[7]
        lineas = @(@{ productoId = $productos[$f[9]]; descripcion = $f[3]; cantidad = $f[4]; precioUnitario = $precio; codigoIva = $f[6] })
    }
    if ($f[2] -ne 3) {  # Bar La Plaza paga en efectivo: se cobro al emitirla
        $cuando = ([datetime]::new($anio - 1, $f[0], $f[1])).AddDays($f[8]).ToString("yyyy-MM-dd", [Globalization.CultureInfo]::InvariantCulture)
        Call POST "/cobros" @{ facturaId = $r.id; importe = $r.total; metodo = "Transferencia"; fecha = $cuando } | Out-Null
    }
}
Paso "$($planAnterior.Count) facturas del anio anterior, cobradas"
$facturas = @()
$fechasCobro = @()  # el dia que vence cada una (o hoy, si aun no ha llegado): se cobran ese dia
foreach ($f in $plan) {
    if ($f[0] -gt $mesActual) { continue }  # no sembramos facturas con fecha futura
    $fecha = "{0:D4}-{1:D2}-{2:D2}" -f $anio, $f[0], $f[1]
    $precio = if ($f[2] -eq 2) { $null } else { $f[5] }  # la tarifa de Talleres Ebro no deja cambiar los precios: lleva los suyos
    $r = Call POST "/facturas" @{
        clienteId = $clientes[$f[2]]
        diasVencimiento = $f[8]
        fechaEmision = $fecha
        porcentajeIrpf = $f[7]
        lineas = @(@{ productoId = $productos[$f[9]]; descripcion = $f[3]; cantidad = $f[4]; precioUnitario = $precio; codigoIva = $f[6] })
    }
    $facturas += $r
    $fechaCobro = ([datetime]::new($anio, $f[0], $f[1])).AddDays($f[8])
    if ($fechaCobro -gt (Get-Date).Date) { $fechaCobro = (Get-Date).Date }
    $fechasCobro += $fechaCobro.ToString("yyyy-MM-dd", [Globalization.CultureInfo]::InvariantCulture)
}
Paso "$($facturas.Count) facturas emitidas"

# 8) Cobros: casi todas menos las 2 ultimas (cartera pendiente), cada una el dia que vence; una parcial.
Write-Host "Cobros"
$cobradas = 0
for ($i = 0; $i -lt $facturas.Count; $i++) {
    if ($i -ge $facturas.Count - 2) { continue }
    if ($facturas[$i].clienteId -eq $clientes[3]) { continue }  # Bar La Plaza paga en efectivo: se cobro al emitir
    $importe = $facturas[$i].total
    if ($i -eq $facturas.Count - 3) { $importe = [math]::Round($facturas[$i].total / 2, 2) }
    Call POST "/cobros" @{ facturaId = $facturas[$i].id; importe = $importe; metodo = "Transferencia"; fecha = $fechasCobro[$i] } | Out-Null
    $cobradas++
}
Paso "$cobradas cobros (1 parcial; 2 facturas quedan pendientes en cartera)"

# 8b) Liquidaciones de comisiones del primer trimestre (si ya ha terminado): al vendedor, lo facturado; al agente,
#     lo cobrado, con su factura de comisiones registrada como gasto en su ficha de acreedor (IVA de la ficha).
#     Lo que va del segundo trimestre en adelante queda pendiente para liquidarlo desde la pantalla de comisiones.
Write-Host "Comisiones"
if ($mesActual -gt 3) {
    $desde = "{0:D4}-01-01" -f $anio
    $hasta = "{0:D4}-03-31" -f $anio
    $fechaLiq = "{0:D4}-04-05" -f $anio
    $numAgente = "AG-{0:D4}-03" -f $anio
    $lv = Call POST "/comisiones/liquidaciones" @{ comercialId = $vendedor; desde = $desde; hasta = $hasta; fecha = $fechaLiq }
    $la = Call POST "/comisiones/liquidaciones" @{ comercialId = $agente; desde = $desde; hasta = $hasta; fecha = $fechaLiq;
        registrarFacturaAgente = $true; numeroFacturaAgente = $numAgente; fechaFacturaAgente = ("{0:D4}-04-08" -f $anio) }
    Paso "2 liquidaciones del 1.er trimestre: $($lv.numero) al vendedor ($($lv.importe) EUR) y $($la.numero) al agente ($($la.importe) EUR, con su factura $numAgente como gasto)"
} else {
    Paso "omitidas (el primer trimestre aun no ha terminado)"
}

# 9) Proveedores y acreedores: condiciones de compra (portes, Incoterm, plazo, pedido minimo) y
#    regimen de IVA, que deciden el IVA y la retencion que se proponen en sus gastos y pedidos.
Write-Host "Proveedores"
$proveedores = @{}
$proveedores.papeleria = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.transferencia30; nombre = "Papeleria Turia SL"; nifFiscal = "A11111119"; iban = "ES79 2100 0813 6101 2345 6789"; email = "pedidos@papeleriaturia.example"; codigoIvaDefecto = "IVA21"; criterioCaja = $true; portes = "Pagados"; plazoEntregaDias = 2; pedidoMinimo = 60; observacionesDocumentos = "Entregar en recepcion, de 9:00 a 14:00."; calle = "Calle de Cuba 15"; codigoPostal = "46006"; poblacion = "Valencia"; provincia = "Valencia" }).id
$proveedores.muller = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.confirming90; nombre = "Maschinenbau Muller GmbH"; nifIva = "DE123456789"; pais = "DE"; iban = "DE89 3704 0044 0532 0130 00"; poblacion = "Stuttgart"; calle = "Industriestrasse 40"; codigoPostal = "70565"; provincia = "Baden-Wurttemberg"; regimenIva = "Intracomunitario"; incoterm = "FCA"; portes = "Debidos"; plazoEntregaDias = 21; observacionesDocumentos = "Indicar el n. de maquina en cada pedido de recambios." }).id
$proveedores.asesora = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.transferencia30; nombre = "Laura Gomez Asesora Fiscal"; nifFiscal = "22222222J"; esAcreedor = $true; tipo = "Profesional"; tipoAcreedor = "Profesional"; porcentajeIrpfDefecto = 15; claveRetencion = "G01"; calle = "Gran Via Marques del Turia 49"; codigoPostal = "46005"; poblacion = "Valencia"; provincia = "Valencia" }).id
$proveedores.arrendador = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.recibo30; nombre = "Inmuebles Ruzafa SL"; nifFiscal = "B46123451"; esAcreedor = $true; tipoAcreedor = "Arrendador"; porcentajeIrpfDefecto = 19; claveRetencion = "ARR"; calle = "Calle de Sueca 30"; codigoPostal = "46006"; poblacion = "Valencia"; provincia = "Valencia" }).id
$proveedores.electrica = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.recibo30; nombre = "Electrica del Turia SA"; nifFiscal = "A46111118"; esAcreedor = $true; tipoAcreedor = "Suministros"; tipo = "Suministros"; calle = "Avenida de Aragon 30"; codigoPostal = "46021"; poblacion = "Valencia"; provincia = "Valencia" }).id
$proveedores.agricultor = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.pagare60; nombre = "Joaquin Perez Lloret"; nifFiscal = "11111111H"; regimenIva = "Agricultura"; porcentajeIrpfDefecto = 2; claveRetencion = "H01" }).id
$proveedores.distribuidora = (Call POST "/proveedores" @{ formaPagoDefectoId = $formas.transferencia30; nombre = "Distribuciones Graficas Albufera SL"; nifFiscal = "B46444444"; iban = "ES71 0030 2053 0912 3456 7895"; email = "comercial@graficasalbufera.example"; codigoIvaDefecto = "IVA21"; portes = "Pagados"; plazoEntregaDias = 1; calle = "Cami de l'Alter 8"; codigoPostal = "46470"; poblacion = "Catarroja"; provincia = "Valencia" }).id
# Telefonos, web, emails por uso y personas de contacto de los proveedores (estan en su sujeto).
$contactoProveedores = @{
    papeleria = @{ telefono = "963 734 210"; emails = @(@{ email = "facturacion@papeleriaturia.example"; uso = "Facturas" });
        comunicaciones = @{ estado = "Acepta"; fecha = "2025-01-15"; origen = "Alta como proveedor" };
        contactos = @(@{ nombre = "Rosa Climent"; cargo = "Atencion a empresas"; telefono = "963 734 212"; email = "rosa.climent@papeleriaturia.example"; principal = $true }) }
    muller = @{ telefono = "+49 711 400 200"; web = "www.mueller-maschinenbau.example";
        contactos = @(@{ nombre = "Klaus Becker"; cargo = "Export Sales"; email = "k.becker@mueller-maschinenbau.example"; principal = $true }) }
    asesora = @{ telefono = "963 410 220"; movil = "622 310 410" }
    electrica = @{ telefono = "900 100 200"; web = "www.electricaturia.example" }
}
foreach ($k in $contactoProveedores.Keys) {
    $p = Call GET "/proveedores/$($proveedores[$k])"
    if ($p.sujetoId) { $null = Call PUT "/sujetos/$($p.sujetoId)/contactabilidad" $contactoProveedores[$k] }
}
Paso "7 proveedores y acreedores: criterio de caja con pedido minimo, intracomunitario (INTRA), agricultor en REAGP, asesora (profesional, IRPF 15 %), arrendador (19 % al 115) y suministros; cada uno con su forma de pago"
# Regla de contabilizacion por tipo: lo que se compra a proveedores de Suministros va a la 628.
$null = Call POST "/contabilidad/reglas" @{ sentido = "Compra"; tipoTercero = "Suministros"; cuentaCodigo = "628" }
Paso "1 regla de contabilizacion por tipo: las compras a Suministros van a la 628"

# 9b) Agricultores y socios: regimen de IVA (REAGP con compensacion o general), retencion con clave H y la ficha de
#     proveedor con la que se le compra, cuya parte fiscal se lleva desde el agricultor.
Write-Host "Agricultores"
$joaquin = Call POST "/agricultores" @{ nombre = "Joaquin Perez Lloret"; nombreComercial = "Huerta Perez"; nifFiscal = "11111111H"; calle = "Cami de la Mar, 4"; codigoPostal = "46470"; poblacion = "Catarroja"; provincia = "Valencia"; esSocio = $true; numeroSocio = "007"; fechaAlta = "2019-03-01"; regimen = "Reagp"; codigoImpuesto = "REAGP12"; porcentajeIrpfDefecto = 2; claveRetencion = "H01"; iban = "ES06 3159 0011 1323 4567 8901" }
$null = Call POST "/agricultores/$($joaquin.id)/proveedor" @{}
$sat = Call POST "/agricultores" @{ nombre = "SAT Horticola del Turia"; nifFiscal = "V46123451"; calle = "Carretera de Silla, km 3"; codigoPostal = "46460"; poblacion = "Silla"; provincia = "Valencia"; esSocio = $true; numeroSocio = "012"; fechaAlta = "$($anio - 3)-01-15"; regimen = "General"; codigoImpuesto = "IVA4"; autofacturacionDesde = "$anio-01-01"; observaciones = "Acuerdo de autofacturacion firmado en la asamblea de diciembre." }
$proveedores.sat = (Call POST "/agricultores/$($sat.id)/proveedor" @{}).proveedorId
$null = Call POST "/agricultores" @{ nombre = "Vicent Sorts Ferrer"; nombreComercial = "Granja Les Sorts"; nifFiscal = "33333333P"; calle = "Partida Les Sorts, 18"; codigoPostal = "46200"; poblacion = "Paiporta"; provincia = "Valencia"; regimen = "Reagp"; codigoImpuesto = "REAGP105"; porcentajeIrpfDefecto = 1; claveRetencion = "H02"; observaciones = "Engorde de porcino: retencion del 1 %." }
Paso "3 agricultores: socio en el REAGP al que se le compra con su ficha de proveedor, SAT socia en regimen general con autofacturacion (se le crea su ficha de proveedor) y ganadero en el REAGP al 10,5 % con retencion H02"

# El papel se le compra a la papeleria, y hay un pedido en curso: 4 cajas al precio y con la referencia de sus condiciones. Lleva
# tambien libros, que no le hemos comprado nunca, al 4 %: al facturarlo se propone un gasto por cada tipo de IVA.
$null = Call PUT "/productos/$papel" @{ proveedorHabitualId = $proveedores.papeleria }
# Lo venden dos: la papeleria por cajas, mas barata desde 20 y con la subida del anio que viene ya anunciada, y la distribuidora
# por pales, algo mas cara pero de un dia para otro, que lo factura por cada 100 paquetes. Los libros, con descuento sobre el PVP.
$null = Call PUT "/productos/$papel/proveedores" @{ proveedores = @(
    @{ proveedorId = $proveedores.papeleria; referenciaProveedor = "PT-80A4"; descripcionProveedor = "Papel multifuncion A4 80 g, 500 hojas"; unidadPedido = "caja"; cantidadMinima = 2; plazoEntregaDias = 2; unidadPrecio = "caja";
        observaciones = "Los pedidos de antes de las 12:00 salen el mismo dia."; precios = @(
            @{ desde = "$($anio - 1)-01-01"; precio = 14.9 }, @{ desde = "$anio-01-01"; precio = 15.5 }, @{ desde = "$anio-01-01"; cantidadDesde = 20; precio = 15.5; descuento = 4 },
            @{ desde = "$($anio + 1)-01-01"; precio = 16.1 }, @{ desde = "$($anio + 1)-01-01"; cantidadDesde = 20; precio = 16.1; descuento = 4 }) },
    @{ proveedorId = $proveedores.distribuidora; referenciaProveedor = "80-A4-P"; unidadPedido = "palet"; cantidadMinima = 1; plazoEntregaDias = 1; unidadPrecio = "paquete"; precioPor = 100;
        precios = @(@{ desde = "$anio-01-01"; precio = 315 }) }) }
$null = Call PUT "/productos/$($productos['LIBRO'])/proveedores" @{ proveedores = @(
    @{ proveedorId = $proveedores.distribuidora; referenciaProveedor = "9788412345674"; multiplo = 5; plazoEntregaDias = 3;
        precios = @(@{ desde = "$anio-01-01"; precio = 24; descuento = 40; descuento2 = 5; pvpRecomendado = 24 }) }) }
Paso "Condiciones de compra: el papel de dos proveedores, con precio por caja, tramos, subida anunciada y precio por 100 paquetes, y los libros con descuento sobre el PVP"
$null = Call POST "/compras/pedidos" @{ proveedorId = $proveedores.papeleria; lineas = @(@{ productoId = $papel; descripcion = "Papel A4 80 g"; cantidad = 4 }, @{ productoId = $productos['LIBRO']; descripcion = "Libro tecnico"; cantidad = 10; precioUnitario = 13.2 }) }
Paso "1 pedido de compra de papel en cajas y libros, con dos tipos de IVA"
# Dos almacenes con sus ubicaciones. Lo que llega sin decir donde va a la de su familia o a la suya: los libros a su estanteria
# y al mostrador de la tienda, el papel a la suya salvo el de la distribuidora, que viene en pales y se queda en el suelo.
$general = @(Call GET "/inventario/almacenes")[0].id
$null = Call PUT "/inventario/almacenes/$general" @{ direccion = @{ calle = "Poligono La Red, parcela 14"; codigoPostal = "46470"; poblacion = "Catarroja"; provincia = "Valencia"; pais = "ES" };
    responsable = "Encargado de almacen"; telefono = "961 220 340"; horario = "De 7:00 a 15:00" }
$tienda = (Call POST "/inventario/almacenes" @{ codigo = "TIENDA"; nombre = "Tienda"; horario = "De 10:00 a 14:00" }).id
$null = Call POST "/inventario/almacenes" @{ codigo = "FURGO"; nombre = "Furgoneta de reparto"; tipo = "Movil"; matricula = "4821 KLM" }
$sitios = @{}
foreach ($u in @(@($general, "A-01", "Estanteria de libros"), @($general, "A-02", "Papel y envases"), @($general, "B-01", "Bebidas"), @($general, "SUELO", "Pales"), @($tienda, "MOSTRADOR", "Mostrador"), @($tienda, "NEVERA", "Nevera"))) {
    $sitios[$u[1]] = @{ almacenId = $u[0]; ubicacionId = (Call POST "/inventario/ubicaciones" @{ almacenId = $u[0]; codigo = $u[1]; nombre = $u[2] }).id }
}
# Dos pasillos de preparacion de una vez, y un sitio para lo que hay que revisar: lo que se deja alli no se sirve.
$null = Call POST "/inventario/almacenes/$general/ubicaciones/serie" @{ patron = @{ pasillos = "C-D"; estanterias = "01-04"; alturas = "1-3"; separador = "-" };
    comunes = @{ tipo = "Picking"; cargaMaximaKg = 1200; capacidadPales = 2; volumenM3 = 4.5 }; ordenDesde = 10; previsualizar = $false }
$null = Call POST "/inventario/ubicaciones" @{ almacenId = $general; codigo = "CUARENTENA"; nombre = "Pendiente de revisar"; tipo = "Cuarentena" }
$null = Call PUT "/inventario/ubicaciones-defecto/familias/$($familias['libros'])" @{ reglas = @($sitios["A-01"], $sitios["MOSTRADOR"]) }
$null = Call PUT "/inventario/ubicaciones-defecto/productos/$papel" @{ reglas = @($sitios["A-02"], ($sitios["SUELO"] + @{ proveedorId = $proveedores.distribuidora })) }
# Lo que ya habia estaba sin colocar: se pasa a su sitio.
foreach ($c in @(@($productos['LIBRO'], "A-01"), @($papel, "A-02"))) {
    foreach ($e in (Call GET "/inventario/stock/producto/$($c[0])")) {
        if ($e.cantidad -gt 0) {
            $null = Call POST "/inventario/traspaso" @{ productoId = $c[0]; almacenOrigenId = $general; almacenDestinoId = $general; cantidad = $e.cantidad; ubicacionDestinoId = $sitios[$c[1]].ubicacionId; motivo = "Colocar en su estanteria" }
        }
    }
}
Paso "Almacen general, tienda y furgoneta, con sus ubicaciones y donde se guardan los libros y el papel"
# Otro a la distribuidora, ya recibido: 5 libros con el 42+5 pactado por telefono en vez del 40+5. Al recibirlo queda como su precio.
$libros = Call POST "/compras/pedidos" @{ proveedorId = $proveedores.distribuidora; fecha = ("{0}-{1:d2}-01" -f $anio, $mesActual); lineas = @(@{ productoId = $productos['LIBRO']; descripcion = "Libro tecnico"; cantidad = 5; precioUnitario = 24; descuento = 42; descuento2 = 5 }) }
$null = Call POST "/compras/pedidos/$($libros.id)/confirmar"
$null = Call POST "/compras/pedidos/$($libros.id)/recibir" @{ referencia = "ALB-20931"; almacenId = $general; lineas = @(@{ lineaPedidoId = $libros.lineas[0].id; cantidad = 5 }) }
Paso "1 pedido de libros recibido con un descuento mejor que el de la tarifa, que queda como precio de la distribuidora"
# Un articulo por lotes: 180 dias de vida util y no se sirve con menos de 30. Un pedido suyo llega en dos lotes: el que caduca
# antes ya no tiene vida para servirse y sale en Caducidades; el otro, sin fecha en el albaran, toma la de su vida util.
$zumo = (Call POST "/productos" @{ nombre = "Zumo de naranja 1 l"; referencia = "ZUMO-1L"; clase = "Mercaderia"; unidad = "botella"; precioUnitario = 2.4; precioCompra = 1.35
    codigoIva = "IVA10"; controlarStock = $true; seguimiento = "Lote"; vidaUtilDias = 180; diasMinimosVida = 30; proveedorHabitualId = $proveedores.distribuidora; codigoIntrastat = "20091200"; paisOrigen = "ES"; pesoNeto = 1.04 }).id
$null = Call PUT "/inventario/ubicaciones-defecto/productos/$zumo" @{ reglas = @($sitios["B-01"], $sitios["NEVERA"]) }
$zumos = Call POST "/compras/pedidos" @{ proveedorId = $proveedores.distribuidora; lineas = @(@{ productoId = $zumo; descripcion = "Zumo de naranja 1 l"; cantidad = 120; precioUnitario = 1.35 }) }
$null = Call POST "/compras/pedidos/$($zumos.id)/confirmar"
$null = Call POST "/compras/pedidos/$($zumos.id)/recibir" @{ referencia = "ALB-21107"; almacenId = $general; lineas = @(@{ lineaPedidoId = $zumos.lineas[0].id; cantidad = 120; lotes = @(
    @{ codigo = "ZN-0412"; cantidad = 24; caducidad = (Get-Date).AddDays(21).ToString("yyyy-MM-dd"); loteProveedor = "L-88120" }, @{ codigo = "ZN-0533"; cantidad = 96; loteProveedor = "L-88954" }) }) }
# Cuanto debe haber en cada sitio: el zumo de la tienda se trae del general por cajas de 6, mas en verano; en el general se compra.
$null = Call PUT "/inventario/niveles-stock/productos/$zumo" @{ niveles = @(
    @{ almacenId = $general; minimo = 60; maximo = 240; multiplo = 6; plazoEntregaDias = 3 },
    @{ almacenId = $tienda; minimo = 18; maximo = 48; multiplo = 6; reponer = "Traspaso"; almacenOrigenId = $general },
    @{ almacenId = $tienda; desdeMes = 6; hastaMes = 9; minimo = 48; maximo = 120; multiplo = 6; reponer = "Traspaso"; almacenOrigenId = $general }) }
# La tienda se surte del almacen general: del zumo sale el lote que antes caduca y va a la nevera; los libros, al mostrador.
foreach ($t in @(@($zumo, 30), @($productos['LIBRO'], 8))) {
    $null = Call POST "/inventario/traspaso" @{ productoId = $t[0]; almacenOrigenId = $general; almacenDestinoId = $tienda; cantidad = $t[1]; repartir = $true; motivo = "Reponer la tienda" }
}
Paso "Zumo por lotes, con vida util y dias minimos al servir, un pedido recibido en dos lotes, la tienda surtida del almacen general y sus niveles de stock por almacen y temporada"

# 10) Gastos repartidos por el anio. Los de la oficina van a su centro de coste. Los de un proveedor de ficha no indican IVA ni retencion: los toman de su ficha.
#     Al agricultor del REAGP la empresa le expide el recibo de compensacion (serie RC) y a la SAT, con acuerdo de
#     autofacturacion, su factura (serie AF): ni uno ni otro llevan n. de factura del proveedor.
Write-Host "Gastos"
$gastos = @(
    @(1, "Alquiler oficina enero", 400, $null, "arrendador"),
    @(2, "Suministros", 120, $null, "electrica"),
    @(3, "Software (suscripciones)", 90, "IVA21", $null),
    @(3, "Recambios de la envasadora", 850, $null, "muller"),
    @(4, "Alquiler oficina abril", 400, $null, "arrendador"),
    @(4, "Naranja para zumo (campana)", 1200, $null, "agricultor"),
    @(5, "Material de oficina", 65, $null, "papeleria"),
    @(5, "Tomate de industria (campana)", 2400, $null, "sat"),
    @(6, "Asesoria trimestral", 180, $null, "asesora"),
    @(7, "Publicidad online", 250, "IVA21", $null),
    @(8, "Formacion externa", 300, "IVA21", $null)
)
$nGastos = 0
$expedidos = @{}
foreach ($g in $gastos) {
    if ($g[0] -gt $mesActual) { continue }
    $fecha = "{0:D4}-{1:D2}-05" -f $anio, $g[0]
    $cuerpo = @{ concepto = $g[1]; baseImponible = $g[2]; fecha = $fecha }
    if ($g[3]) { $cuerpo.codigoIva = $g[3] }
    if ($g[4] -in "arrendador", "electrica", "papeleria", "asesora") { $cuerpo.centroCosteId = $centros["ADM"] }
    if ($g[4]) {
        $cuerpo.proveedorId = $proveedores[$g[4]]
        if ($g[4] -eq "agricultor") { $cuerpo.lugarOperacion = "Almacen de la cooperativa, Catarroja" }
        elseif ($g[4] -ne "sat") { $cuerpo.numeroFacturaProveedor = "{0:D2}-{1:D3}" -f $g[0], ($nGastos + 1) }
    }
    $gasto = Call POST "/gastos" $cuerpo
    if ($g[4] -eq "agricultor" -or $g[4] -eq "sat") { $expedidos[$g[4]] = $gasto }
    $nGastos++
}
Paso "$nGastos gastos (de proveedores y acreedores de ficha, con su IVA: IVA21, INTRA, REAGP12, IVA4 y su retencion: 15 %, 19 % ARR, 2 %)"
if ($expedidos.ContainsKey("agricultor")) {
    $recibo = $expedidos.agricultor
    $null = Call POST "/gastos/$($recibo.id)/firma" @{ fecha = "$anio-04-07" }
    Paso "Recibo de compensacion $($recibo.numeroFacturaProveedor) a Joaquin Perez (REAGP 12 %), firmado por el"
}
if ($expedidos.ContainsKey("sat")) {
    Paso "Autofactura $($expedidos.sat.numeroFacturaProveedor) de la SAT Horticola del Turia (IVA 4 %), pendiente de su conformidad"
}

# 10b) Un presupuesto con los precios del cliente: no los lleva escritos, salen de los suyos (papel a precio cerrado y libros
#      con el descuento de su tarifa y el especial).
Write-Host "Presupuestos"
$presupuesto = Call POST "/presupuestos" @{ clienteId = $clientes[2]; diasValidez = 30; lineas = @(
    @{ productoId = $papel; cantidad = 100 }, @{ productoId = $productos["LIBRO"]; cantidad = 6 }, @{ productoId = $pack; cantidad = 3 }) }
Paso "presupuesto $($presupuesto.numeroCompleto) a Talleres Ebro, con sus precios"
$oferta = Call POST "/presupuestos" @{ clienteId = $clientes[3]; diasValidez = 30; lineas = @(@{ productoId = $productos["TARRINA"]; cantidad = 5000 }, @{ productoId = $film; cantidad = 2 }) }
Paso "presupuesto $($oferta.numeroCompleto) a Bar La Plaza: avisa del impuesto del plastico que se anadira en la factura"

# Pedidos de compra: uno que debia haber llegado, repartido entre el almacen y la tienda, con sus portes y sus pales; otro en dolares a un proveedor de
# Estados Unidos, enviado y cambiado despues, con el flete que factura el transitario; y otro servido en parte, con lo que no va a llegar cerrado.
# Los portes de la papeleria se anaden solos a sus pedidos, y la descarga con grua esta guardada para elegirla.
# Antes, las compras de papel y de libros de los dos ultimos anios, ya pagadas: con ellas se ve como han cambiado los precios.
Write-Host "Compras anteriores"
$anioCompras = (Get-Date).Year
$comprasAnteriores = @(
    @(($anioCompras - 1), 2, 12, $proveedores.papeleria, $papel, 30, 12.9), @(($anioCompras - 1), 5, 21, $proveedores.papeleria, $papel, 40, 13.1), @(($anioCompras - 1), 6, 10, $proveedores.distribuidora, $productos["LIBRO"], 24, 11.8),
    @(($anioCompras - 1), 10, 3, $proveedores.papeleria, $papel, 45, 13.45), @(($anioCompras - 1), 11, 18, $proveedores.distribuidora, $productos["LIBRO"], 12, 12.1), @($anioCompras, 1, 22, $proveedores.papeleria, $papel, 36, 13.6),
    @($anioCompras, 4, 8, $proveedores.distribuidora, $productos["LIBRO"], 30, 12.4), @($anioCompras, 6, 17, $proveedores.papeleria, $papel, 50, 13.95), @($anioCompras, 9, 24, $proveedores.distribuidora, $productos["LIBRO"], 18, 12.75)
) | Where-Object { [datetime]::new($_[0], $_[1], $_[2]) -lt (Get-Date).Date.AddDays(-40) }
$cuantasAnteriores = 0
foreach ($c in $comprasAnteriores) {
    $cuantasAnteriores++
    $diaCompra = [datetime]::new($c[0], $c[1], $c[2])
    $compraAnterior = Call POST "/compras/facturas" @{ proveedorId = $c[3]; numeroFacturaProveedor = "$($c[0] % 100)-$(1180 + $cuantasAnteriores * 37)"; fechaFactura = $diaCompra.ToString("yyyy-MM-dd"); fecha = $diaCompra.ToString("yyyy-MM-dd")
        concepto = "Reposicion de almacen"; lineas = @(, @{ productoId = $c[4]; cantidad = $c[5]; unidad = $(if ($c[4] -eq $papel) { "caja" } else { $null }); precioUnitario = $c[6] }) }
    $null = Call POST "/pagos" @{ gastoId = $compraAnterior.id; importe = $compraAnterior.total; fecha = $diaCompra.AddDays(30).ToString("yyyy-MM-dd"); metodo = "Transferencia" }
}
Paso "$cuantasAnteriores facturas de papel y de libros anteriores, pagadas"
Write-Host "Pedidos de compra"
$null = Call POST "/parametros/conceptos-compra" @{ concepto = "Portes"; valor = 18; destino = "Aparte"; cuenta = "624"; enCoste = $true; orden = 10; ambito = "Proveedor"; proveedorDestinoId = $proveedores.papeleria; conceptoEnIdiomas = @{ en = "Shipping" } }
$null = Call POST "/parametros/conceptos-compra" @{ concepto = "Descarga con grua"; valor = 85; destino = "Aparte"; enCoste = $true; orden = 20; ambito = "AMano" }
$hoyCompras = (Get-Date).Date
$enTienda = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $proveedores.papeleria; fecha = $hoyCompras.AddDays(-9).ToString("yyyy-MM-dd"); fechaPrevista = $hoyCompras.AddDays(-2).ToString("yyyy-MM-dd")
    almacenId = $general; referencia = "PRES-0448"; atencionDe = "Rosa Climent"; lineas = @(@{ productoId = $papel; cantidad = 20 }, @{ productoId = $papel; cantidad = 3; almacenId = $tienda })
    conceptos = @(@{ concepto = "Pales retornables"; valor = 7.5; linea = 1 }, @{ concepto = "Portes"; valor = 18; cuenta = "624"; enCoste = $true }
        @{ concepto = "Descuento de campana"; valor = 3; calculo = "Porcentaje"; esAbono = $true; destino = "EnElPrecio" }) }
$null = Call POST "/compras/pedidos/$($enTienda.id)/marcar-enviado" @{ via = "Email"; destinatario = "pedidos@papeleriaturia.example" }
$boston = (Call POST "/proveedores" @{ nombre = "Boston Packaging Inc"; nifFiscal = "04-3218899"; pais = "US"; poblacion = "Boston"; provincia = "Massachusetts"; calle = "88 Harbor Street"; codigoPostal = "02110"
    divisa = "USD"; idioma = "en"; regimenIva = "Importacion"; incoterm = "FOB"; plazoEntregaDias = 30 }).id
$transitario = (Call POST "/proveedores" @{ nombre = "Transitarios del Puerto SL"; nifFiscal = "B46331203"; poblacion = "Valencia"; provincia = "Valencia"; calle = "Avenida del Puerto 210"; codigoPostal = "46023" }).id
$enDolares = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $boston; referencia = "Q-3381"; notasInternas = "Recogera el transitario en Boston."; lineas = @(
        @{ descripcion = "Precintadora semiautomatica CS-50"; cantidad = 2; precioUnitario = 1480 }, @{ descripcion = "Rodillo de recambio"; cantidad = 12; precioUnitario = 38.5; descuento = 5 }
        @{ productoId = $film; cantidad = 60; precioUnitario = 5.1 })
    conceptos = @(@{ concepto = "Embalaje de exportacion"; valor = 65; enCoste = $true }, @{ concepto = "Flete maritimo"; valor = 420; destino = "SoloCoste"; acreedorId = $transitario }) }
$null = Call POST "/compras/pedidos/$($enDolares.id)/marcar-enviado" @{ via = "Web"; destinatario = "orders.bostonpackaging.example" }
$null = Call PUT "/compras/pedidos/$($enDolares.id)" @{ referencia = $enDolares.referencia; notasInternas = $enDolares.notasInternas; incoterm = $enDolares.incoterm; compradorId = $enDolares.compradorId; almacenId = $enDolares.almacenId; fechaPrevista = $hoyCompras.AddDays(45).ToString("yyyy-MM-dd") }
$estantes = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorTexto = "Metalicas del Jucar"; fecha = $hoyCompras.AddDays(-5).ToString("yyyy-MM-dd")
    lineas = @(@{ descripcion = "Estanteria metalica 200 x 100 x 40"; cantidad = 10; precioUnitario = 64; codigoIva = "IVA21" }) }
$null = Call POST "/compras/pedidos/$($estantes.id)/marcar-enviado" @{ via = "Telefono"; destinatario = "Ramon" }
$null = Call POST "/compras/pedidos/$($estantes.id)/recibir" @{ referencia = "A-1190"; lineas = @(@{ lineaPedidoId = $estantes.lineas[0].id; cantidad = 8 }) }
$null = Call POST "/compras/pedidos/$($estantes.id)/cerrar-pendiente" @{ motivo = "Modelo descatalogado" }
Paso "$($enTienda.numeroCompleto) de papel con entrega vencida, $($enDolares.numeroCompleto) en dolares y $($estantes.numeroCompleto) servido en parte, con el resto cerrado"
# Dos pedidos a la distribuidora que llegan en un solo albaran, con su transporte, un lote para cada fecha y un expositor sin cargo; y una compra de mostrador, sin
# pedido, en la que falta por saber un precio.
$paraGeneral = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $proveedores.distribuidora; fecha = $hoyCompras.AddDays(-6).ToString("yyyy-MM-dd"); referencia = "W-5512"; almacenId = $general
    lineas = @(@{ productoId = $zumo; cantidad = 60 }, @{ productoId = $productos['LIBRO']; cantidad = 6 }) }
$paraTienda = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $proveedores.distribuidora; fecha = $hoyCompras.AddDays(-3).ToString("yyyy-MM-dd"); almacenId = $tienda
    lineas = @(@{ productoId = $productos['LIBRO']; cantidad = 4 }) }
$ayerCompras = $hoyCompras.AddDays(-1).ToString("yyyy-MM-dd")
$juntos = Call POST "/compras/albaranes" @{ proveedorId = $proveedores.distribuidora; fecha = $ayerCompras; referencia = "ALB-21644"; matricula = "4821 LKM"; conductor = "Andres Pla"
    fechaSalida = $ayerCompras; fechaLlegada = $ayerCompras; bultos = 7; pesoKg = 74.5; observaciones = "Una caja de libros abierta, sin faltas."; lineas = @(
        @{ lineaPedidoId = $paraGeneral.lineas[0].id; cantidad = 60; lotes = @(
            @{ codigo = "ZN-0611"; cantidad = 36; caducidad = $hoyCompras.AddDays(150).ToString("yyyy-MM-dd") }, @{ codigo = "ZN-0612"; cantidad = 24; caducidad = $hoyCompras.AddDays(172).ToString("yyyy-MM-dd") }) },
        @{ lineaPedidoId = $paraGeneral.lineas[1].id; cantidad = 5 }, @{ lineaPedidoId = $paraTienda.lineas[0].id; cantidad = 4 },
        @{ descripcion = "Expositor de carton"; cantidad = 1; precioUnitario = 0; codigoIva = "IVA21" })
    conceptos = @(, @{ concepto = "Portes"; valor = 12.5; cuenta = "624"; enCoste = $true }) }
$directo = Call POST "/compras/albaranes" @{ proveedorId = $proveedores.papeleria; fecha = $hoyCompras.AddDays(-2).ToString("yyyy-MM-dd"); referencia = "TK-0092"; almacenId = $tienda; lineas = @(
    @{ productoId = $papel; cantidad = 5 }, @{ descripcion = "Archivadores de palanca"; cantidad = 12; sinPrecio = $true; codigoIva = "IVA21" }) }
Paso "albaran $($juntos.numeroCompleto) con lo de dos pedidos de la distribuidora y $($directo.numeroCompleto) de la papeleria, sin pedido y con un precio pendiente"
# Facturas de compra: dos albaranes de la papeleria en una sola, con el papel mas caro que en ellos y sus portes, dos vencimientos y el original adjunto; y la del taller,
# con una parte del IVA no deducible y la tasa que pago por la empresa.
$entregasCompra = @(@(17, "A-6613", 20), @(11, "A-6640", 15)) | ForEach-Object {
    Call POST "/compras/albaranes" @{ proveedorId = $proveedores.papeleria; fecha = $hoyCompras.AddDays(-$_[0]).ToString("yyyy-MM-dd"); referencia = $_[1]; almacenId = $general
        lineas = @(, @{ productoId = $papel; cantidad = $_[2] }) } }
$propuestaCompra = Call POST "/compras/facturas/lineas" @{ albaranes = @($entregasCompra | ForEach-Object { $_.id }) }
$lineasFactura = @($propuestaCompra.lineas | ForEach-Object {
    @{ lineaAlbaranId = $_.lineaAlbaranId; conceptoId = $_.conceptoId; cuenta = $_.cuenta; productoId = $_.productoId; descripcion = $_.descripcion; cantidad = $_.cantidad; unidad = $_.unidad; codigoIva = $_.codigoIva
       descuento = $_.descuento; descuento2 = $_.descuento2; precioUnitario = [math]::Round($_.precioUnitario + $(if ($_.productoId) { 0.1 } else { 0 }), 4) } })
$facturaCompra = @{ proveedorId = $proveedores.papeleria; numeroFacturaProveedor = "2214/26"; fechaFactura = $hoyCompras.AddDays(-9).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-8).ToString("yyyy-MM-dd"); lineas = $lineasFactura }
$totalCompra = (Call POST "/compras/facturas/calcular" @{ factura = $facturaCompra }).factura.total
$mitadCompra = [math]::Round($totalCompra / 2, 2)
$facturaCompra.totalFactura = $totalCompra
$facturaCompra.vencimientos = @(@{ fecha = $hoyCompras.AddDays(21).ToString("yyyy-MM-dd"); importe = $mitadCompra }, @{ fecha = $hoyCompras.AddDays(51).ToString("yyyy-MM-dd"); importe = [math]::Round($totalCompra - $mitadCompra, 2) })
$dePapel = Call POST "/compras/facturas" $facturaCompra
$null = Call POST "/compras/facturas/$($dePapel.id)/adjuntos" @{ nombre = "Factura 2214-26.pdf"; contenido = (-join (
    "JVBERi0xLjQKMSAwIG9iago8PC9UeXBlL0NhdGFsb2cvUGFnZXMgMiAwIFI+PgplbmRvYmoKMiAwIG9iago8PC9UeXBlL1BhZ2VzL0tpZHNbMyAwIFJdL0NvdW50IDE+PgplbmRvYmoKMyAwIG9iag",
    "o8PC9UeXBlL1BhZ2UvUGFyZW50IDIgMCBSL01lZGlhQm94WzAgMCA1OTUgODQyXS9Db250ZW50cyA0IDAgUi9SZXNvdXJjZXM8PC9Gb250PDwvRjEgNSAwIFI+Pj4+Pj4KZW5kb2JqCjQgMCBvYmoK",
    "PDwvTGVuZ3RoIDE1MD4+c3RyZWFtCkJUIC9GMSAxMiBUZiA3MiA3NjAgVGQgMTggVEwgKFBhcGVsZXJpYSBUdXJpYSBTTCkgVGogVCogKEZhY3R1cmEgMjIxNC8yNikgVGogVCogKEFsYmFyYW5lcy",
    "BBLTY2MTMgeSBBLTY2NDApIFRqIFQqIChEb2N1bWVudG8gZGUgZGVtb3N0cmFjaW9uKSBUaiBUKiBFVAplbmRzdHJlYW0KZW5kb2JqCjUgMCBvYmoKPDwvVHlwZS9Gb250L1N1YnR5cGUvVHlwZTEv",
    "QmFzZUZvbnQvSGVsdmV0aWNhPj4KZW5kb2JqCnhyZWYKMCA2CjAwMDAwMDAwMDAgNjU1MzUgZiAKMDAwMDAwMDAwOSAwMDAwMCBuIAowMDAwMDAwMDU0IDAwMDAwIG4gCjAwMDAwMDAxMDUgMDAwMD",
    "AgbiAKMDAwMDAwMDIxNyAwMDAwMCBuIAowMDAwMDAwNDE1IDAwMDAwIG4gCnRyYWlsZXIKPDwvU2l6ZSA2L1Jvb3QgMSAwIFI+PgpzdGFydHhyZWYKNDc4CiUlRU9GCg==")) }
$delTaller = Call POST "/compras/facturas" @{ proveedorTexto = "Talleres Huerta Sur SL"; proveedorNif = "B46204178"; numeroFacturaProveedor = "T-0381"; fechaFactura = $hoyCompras.AddDays(-4).ToString("yyyy-MM-dd"); concepto = "Revision e ITV de la furgoneta"
    centroCosteId = $centros.ADM; lineas = @(
        @{ descripcion = "Revision y cambio de aceite"; cantidad = 1; precioUnitario = 186.4; codigoIva = "IVA21"; porcentajeDeducible = 50; cuenta = "622" },
        @{ descripcion = "Tasa de la ITV"; cantidad = 1; precioUnitario = 41.3; suplido = $true }) }
Paso "facturas de compra $($dePapel.numeroCompleto), de dos albaranes y a dos vencimientos, con su original, y $($delTaller.numeroCompleto), con IVA deducible al 50 % y un suplido"
# La descarga con plataforma que no estaba prevista se reparte entre los tres albaranes y sube el coste de su mercancia.
$descargaCompra = Call POST "/compras/facturas" @{ proveedorId = $acreedorTba; numeroFacturaProveedor = "TBA-2198"; fechaFactura = $hoyCompras.AddDays(-3).ToString("yyyy-MM-dd"); concepto = "Descarga con plataforma"
    lineas = @(, @{ descripcion = "Descarga con plataforma elevadora"; cantidad = 1; precioUnitario = 48; codigoIva = "IVA21"; cuenta = "624"
        imputa = @{ reparto = "PorImporte"; albaranes = @(@($juntos.id) + @($entregasCompra | ForEach-Object { $_.id })) } }) }
Paso "factura $($descargaCompra.numeroCompleto) de la descarga, imputada al coste de $(@($descargaCompra.lineas[0].imputa.albaranes).Count) albaranes"
# Rectificativas de los proveedores: la papeleria abona lo que cobro de mas por el papel, que se descuenta de su factura; la descarga ya se habia pagado cuando la rebajan, y
# queda dinero a favor de la empresa.
$abonoPapel = Call POST "/compras/facturas" @{ numeroFacturaProveedor = "R-31/26"; fechaFactura = $hoyCompras.AddDays(-5).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-5).ToString("yyyy-MM-dd")
    concepto = "Diferencia de precio del papel"; rectifica = @{ metodo = "Diferencias"; causa = "DiferenciaPrecio"; facturas = @(, @{ facturaId = $dePapel.id }) }
    lineas = @($dePapel.lineas | Where-Object { $_.productoId } | ForEach-Object { @{ rectificaLineaId = $_.id; cantidad = $_.cantidad; precioUnitario = -0.1 } }) }
$null = Call POST "/pagos" @{ gastoId = $descargaCompra.id; importe = $descargaCompra.total; fecha = $hoyCompras.AddDays(-2).ToString("yyyy-MM-dd"); metodo = "Transferencia" }
$abonoDescarga = Call POST "/compras/facturas" @{ numeroFacturaProveedor = "TBA-R-014"; fechaFactura = $hoyCompras.AddDays(-1).ToString("yyyy-MM-dd"); concepto = "Bonificacion de la descarga"
    rectifica = @{ metodo = "Diferencias"; causa = "DescuentoPosterior"; explicacion = "Espera en el muelle"; facturas = @(, @{ facturaId = $descargaCompra.id }) }
    lineas = @(, @{ rectificaLineaId = $descargaCompra.lineas[0].id; cantidad = 1; precioUnitario = -12 }) }
Paso "rectificativas de compra $($abonoPapel.numeroCompleto), descontada de la factura del papel, y $($abonoDescarga.numeroCompleto), con $(-$abonoDescarga.total) EUR a favor de la empresa"
# Devoluciones a proveedores: unas cajas de papel mojadas, ya abonadas; otras de otro albaran, pendientes de abono; unos zumos que aun no se habian facturado, y dos libros de los que el
# proveedor ha repuesto uno.
function Devolver($albaran, $linea, $cantidad, $dias, $causa, $mas = @{}) {
    $suya = $albaran.lineas[$linea]
    $devuelta = @{ lineaAlbaranId = $suya.id; cantidad = $cantidad }
    if (@($suya.lotes).Count -gt 0) { $devuelta.lotes = @(, @{ codigo = $suya.lotes[0].codigo; cantidad = $cantidad }) }
    Call POST "/compras/devoluciones" (@{ fecha = $hoyCompras.AddDays(-$dias).ToString("yyyy-MM-dd"); causa = $causa; enviar = $true; lineas = @(, $devuelta) } + $mas)
}
$mojadas = Devolver $entregasCompra[0] 0 3 6 "Deteriorada" @{ autorizacion = "RMA-2198"; explicacion = "Embalaje abierto y papel humedo" }
$porAbonar = (Call GET "/compras/devoluciones/$($mojadas.id)/abono").lineas[0]
$abonoMojadas = Call POST "/compras/facturas" @{ numeroFacturaProveedor = "R-37/26"; fechaFactura = $hoyCompras.AddDays(-4).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-3).ToString("yyyy-MM-dd")
    concepto = "Abono del papel devuelto"; rectifica = @{ metodo = "Diferencias"; causa = "DevolucionMercancia"; facturas = @(, @{ facturaId = $porAbonar.facturaId }) }
    lineas = @(, @{ rectificaLineaId = $porAbonar.lineaFacturaId; lineaDevolucionId = $porAbonar.lineaDevolucionId; cantidad = -$porAbonar.cantidad; precioUnitario = $porAbonar.precioUnitario; descuento = $porAbonar.descuento; descuento2 = $porAbonar.descuento2 }) }
$atascan = Devolver $entregasCompra[1] 0 2 2 "Calidad" @{ autorizacion = "RMA-2231"; explicacion = "Se atasca en la impresora" }
$zumosDevueltos = Devolver $juntos 0 12 0 "Caducada"
$librosMal = Devolver $juntos 1 2 0 "Defectuosa" @{ compensacion = "Reposicion"; autorizacion = "DEV-118"; explicacion = "Encuadernacion suelta" }
$repuesto = Call POST "/compras/devoluciones/$($librosMal.id)/reposicion" @{ referencia = "ALB-21702"; lineas = @(, @{ lineaId = $librosMal.lineas[0].id; cantidad = 1 }) }
Paso "devoluciones a proveedores $($mojadas.numeroCompleto), abonada con $($abonoMojadas.numeroCompleto), $($atascan.numeroCompleto), pendiente de abono, $($zumosDevueltos.numeroCompleto), sin facturar, y $($librosMal.numeroCompleto), repuesta en parte con $($repuesto.numeroCompleto)"
# La puesta en marcha que facturan los americanos en dolares: se paga en ellos y sale algo menos de lo que valia al registrarla.
$puestaEnMarcha = Call POST "/compras/facturas" @{ proveedorId = $boston; numeroFacturaProveedor = "BP-10442"; fechaFactura = $hoyCompras.AddDays(-15).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-14).ToString("yyyy-MM-dd")
    concepto = "Puesta en marcha a distancia"; lineas = @(@{ descripcion = "Asistencia para la puesta en marcha de la precintadora"; cantidad = 4; precioUnitario = 95; codigoIva = "ISP"; cuenta = "623" }) }
$pagadaDivisa = (Call POST "/pagos" @{ gastoId = $puestaEnMarcha.id; importe = [math]::Round($puestaEnMarcha.total - 3.12, 2); importeDivisa = 380; metodo = "Transferencia" }).movimientos[0]
Paso "factura $($puestaEnMarcha.numeroCompleto) de Boston Packaging, de 380 USD, pagada con $(-$pagadaDivisa.diferenciaCambio) EUR de diferencia de cambio a favor"

# Importaciones: unas precintadoras de Boston, despachadas por el transitario, que adelanta los derechos y el IVA y los repercute en su factura; un recambio que se
# despacha en el propio aeropuerto y se paga alli, y una ultima factura a la que le falta la declaracion.
$precintadora = (Call POST "/productos" @{ nombre = "Precintadora de mano 50 mm"; referencia = "PREC-50"; clase = "Mercaderia"; precioUnitario = 19.9; precioCompra = 8.6; codigoIva = "IVA21"
    unidad = "ud"; pesoNeto = 0.42; codigoIntrastat = "84223000"; paisOrigen = "US" }).id
function Importar($numero, $albaran, $cantidad, $precio, $dias, $internacional, $origen) {
    $entrada = Call POST "/compras/albaranes" @{ proveedorId = $boston; fecha = $hoyCompras.AddDays(-$dias).ToString("yyyy-MM-dd"); referencia = $albaran; almacenId = $general; internacional = $internacional
        lineas = @(, @{ productoId = $precintadora; cantidad = $cantidad; precioUnitario = $precio; paisOrigen = $origen }) }
    $deEntrada = (Call POST "/compras/facturas/lineas" @{ albaranes = @($entrada.id) }).lineas
    $factura = Call POST "/compras/facturas" @{ proveedorId = $boston; numeroFacturaProveedor = $numero; fechaFactura = $hoyCompras.AddDays(-($dias + 4)).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-$dias).ToString("yyyy-MM-dd")
        lineas = @($deEntrada) }
    @{ entrada = $entrada; factura = $factura }
}
function Declarar($mrn, $dias, $importada, $derechos, $representante, $pago, $aduana) {
    $inicioDua = Call GET "/compras/importaciones/nueva?factura=$($importada.factura.id)"
    $diaDua = $hoyCompras.AddDays(-$dias).ToString("yyyy-MM-dd")
    Call POST "/compras/facturas" @{ proveedorId = $representante; numeroFacturaProveedor = $mrn; fechaFactura = $diaDua; fecha = $diaDua
        lineas = @(, @{ referenciaProveedor = "A00"; descripcion = "Derechos de importacion"; cantidad = 1; precioUnitario = $derechos; imputa = @{ reparto = "PorImporte"; albaranes = @($importada.entrada.id) } })
        dua = @{ clase = "Importacion"; pago = $pago; aduana = $aduana; valorEnAduana = $inicioDua.valorEnAduana; facturas = @($importada.factura.id)
            impuestos = @(, @{ codigoIva = "IVA21"; base = [math]::Round($inicioDua.valorEnAduana + $derechos, 2) }) } }
}
$anioDua = $hoyCompras.ToString("yy")
$maritima = Importar "BP-10498" "PL-5521" 140 9.2 16 @{ modo = "1"; contenedor = "MSCU4821905"; precinto = "FX-4471820"; medio = "MSC Aurora 451E"; conocimiento = "MEDUBO448217"; lugarCarga = "Boston"; lugarDescarga = "Valencia"; paisExpedicion = "US" }
$despacho = Declarar "$($anioDua)ES00461110042157" 15 $maritima 20.18 $transitario "Representante" "ES004611 Valencia maritima"
$pendientesDua = @((Call GET "/compras/facturas/nueva?proveedorId=$transitario").conceptos | Where-Object { $_.origen -eq "Dua" })
$suplidoDua = @((Call POST "/compras/facturas/lineas" @{ proveedorId = $transitario; conceptos = $pendientesDua }).lineas)
$delTransitario = Call POST "/compras/facturas" @{ proveedorId = $transitario; numeroFacturaProveedor = "TP-3302"; fechaFactura = $hoyCompras.AddDays(-13).ToString("yyyy-MM-dd"); fecha = $hoyCompras.AddDays(-12).ToString("yyyy-MM-dd")
    concepto = "Despacho de importacion"; lineas = @($suplidoDua) + @(, @{ descripcion = "Despacho de aduana y gestion documental"; cantidad = 1; precioUnitario = 95; codigoIva = "IVA21"; cuenta = "624"
        imputa = @{ reparto = "PorImporte"; albaranes = @($maritima.entrada.id) } }) }
$aerea = Importar "BP-10533" "PL-5570" 30 9.6 8 @{ modo = "4"; medio = "IB6166"; conocimiento = "075-41872236"; lugarCarga = "Boston Logan (BOS)"; lugarDescarga = "Madrid-Barajas (MAD)" } "MX"
$enAeropuerto = Declarar "$($anioDua)ES00280110098841" 8 $aerea 4.51 $null "Aduana" "ES002801 Madrid-Barajas aeropuerto"
$sinDeclarar = Importar "BP-10587" "PL-5634" 60 9.2 2 @{ modo = "4"; medio = "IB6166"; conocimiento = "075-41880954"; lugarCarga = "Boston Logan (BOS)"; lugarDescarga = "Madrid-Barajas (MAD)" }
Paso "importaciones: $($despacho.numeroCompleto), liquidada con la factura $($delTransitario.numeroCompleto) del transitario; $($enAeropuerto.numeroCompleto), por pagar a la aduana, y la factura $($sinDeclarar.factura.numeroCompleto), pendiente de DUA"

# Impuesto de los envases de plastico: film comprado en Francia, con parte reenviada a Portugal, y el trimestre anterior ya declarado y
# pagado; en este hay otra compra, unas tarrinas devueltas y otras rotas por apuntar, y bandejas compradas aqui y vendidas fuera (A22).
Write-Host "Impuesto de los envases de plastico"
$null = Call PUT "/impuesto-plastico/datos" @{ cipFabricante = "ES00046FP001A"; cipAdquirente = "ES00046AP002B"; mensual = $false; contactoNombre = "Marina Soler"
    contactoTelefono = "963 410 000"; contactoEmail = "administracion@coreevolution.example" }
$dia = (Get-Date).Date
$inicio = (Get-Date -Year $dia.Year -Month ([math]::Floor(($dia.Month - 1) / 3) * 3 + 1) -Day 1).Date
$anterior = $inicio.AddMonths(-3)
$trimestre = "$([int][math]::Floor(($anterior.Month - 1) / 3) + 1)T"
function NoDespues($f) { if ($f -gt $dia) { $dia.ToString("yyyy-MM-dd") } else { $f.ToString("yyyy-MM-dd") } }
function NoAntes($f) { if ($f -lt $inicio) { $inicio } else { $f } }
$frances = (Call POST "/proveedores" @{ nombre = "Films du Midi SARL"; nifIva = "FR12345678901"; pais = "FR"; poblacion = "Perpignan"; calle = "Avenue de l'Espace 12"; codigoPostal = "66000"
    regimenIva = "Intracomunitario" }).id
$portugues = (Call POST "/clientes" @{ nombre = "Embalagens do Douro Lda"; nifIva = "PT501964843"; pais = "PT"; regimenIva = "Intracomunitario"; poblacion = "Vila Nova de Gaia"; calle = "Rua do Cais 40"; codigoPostal = "4400-111" }).id
function ComprarFilm($cantidad, $salida, $referencia) {
    $p = Call POST "/compras/pedidos" @{ proveedorId = $frances; fecha = $salida.ToString("yyyy-MM-dd")
        lineas = @(@{ productoId = $film; descripcion = "Film estirable 500 mm"; cantidad = $cantidad; precioUnitario = 6.4 }) }
    $null = Call POST "/compras/pedidos/$($p.id)/confirmar"
    $null = Call POST "/compras/pedidos/$($p.id)/recibir" @{ referencia = $referencia; almacenId = $general; fechaSalida = $salida.ToString("yyyy-MM-dd")
        lineas = @(@{ lineaPedidoId = $p.lineas[0].id; cantidad = $cantidad }) }
    $null = Call POST "/compras/pedidos/$($p.id)/facturar" @{ numeroFacturaProveedor = $referencia.Replace("BL", "FA"); fechaFactura = (NoDespues ($salida.AddDays(5))) }
}
function VenderFuera($articulo, $cantidad, $cuando) {
    Call POST "/facturas" @{ clienteId = $portugues; fechaEmision = $cuando.ToString("yyyy-MM-dd"); diasVencimiento = 60; lineas = @(@{ productoId = $articulo; cantidad = $cantidad }) }
}
ComprarFilm 60 ($anterior.AddDays(20)) "BL-7741"
$null = Call POST "/compras/facturas" @{ proveedorId = $frances; numeroFacturaProveedor = "FA-7755"; fechaFactura = $anterior.AddDays(28).ToString("yyyy-MM-dd"); fecha = $anterior.AddDays(30).ToString("yyyy-MM-dd")
    concepto = "Formacion en el uso del film"; lineas = @(, @{ descripcion = "Formacion en planta"; cantidad = 1; precioUnitario = 240; cuenta = "623" }) }
$una = VenderFuera $film 15 ($anterior.AddDays(72))
$presentada = Call POST "/impuesto-plastico/presentadas" @{ actividad = "Adquirente"; ejercicio = $anterior.Year; periodo = $trimestre; fecha = (NoDespues ($inicio.AddDays(11))); destino = "Ingresar"
    justificante = "5921234567890" }
$null = Call POST "/impuesto-plastico/presentadas/$($presentada.id)/pago" @{ fecha = (NoDespues ($inicio.AddDays(18))) }
ComprarFilm 25 (NoAntes ($dia.AddDays(-12))) "BL-7902"
$sobraFilm = Call GET "/compras/devoluciones/por-devolver?proveedorId=$frances" | ForEach-Object { $_ } | Where-Object { $_.referencia -eq "BL-7902" } | Select-Object -First 1
$devolucionFilm = Call POST "/compras/devoluciones" @{ causa = "Exceso"; autorizacion = "RET-0457"; transportistaId = $ebx; portes = "Debidos"; bultos = 1; pesoKg = 13; observaciones = "Recogida en el muelle 2, de 8:00 a 14:00."
    lineas = @(, @{ lineaAlbaranId = $sobraFilm.lineas[0].lineaAlbaranId; cantidad = 5 }) }
Paso "devolucion $($devolucionFilm.numeroCompleto) a Francia, pendiente de que la recoja el transportista"
$otra = VenderFuera $bandeja 3000 (NoAntes ($dia.AddDays(-3)))
# Un descuento por lo que suman las dos, de trimestres distintos: una sola rectificativa con lo que cambia, y el 349 corrige el trimestre que ya se declaro.
$rapel = Call POST "/facturas/rectificar" @{ facturaIds = @($una.id, $otra.id); metodo = "Diferencias"; causa = "DescuentoPosterior"; motivo = "Rapel del semestre"
    lineas = @(@{ descripcion = "Rapel del semestre"; cantidad = 1; precioUnitario = -25 }) }
Paso "rectificativa $($rapel.numeroCompleto): un descuento de 25 EUR repartido entre las facturas $($una.numeroCompleto) y $($otra.numeroCompleto) a Portugal"
$tarrinas = Call POST "/facturas" @{ clienteId = $clientes[3]; lineas = @(@{ productoId = $productos["TARRINA"]; cantidad = 1000 }) }
$null = Call POST "/facturas/rectificar" @{ facturaIds = @($tarrinas.id); metodo = "Diferencias"; causa = "DevolucionMercancia"; motivo = "Devuelve 200 tarrinas"
    lineas = @(@{ lineaId = @($tarrinas.lineas)[0].id; cantidad = 800 }) }
# Las tarrinas se pagaron al contado, asi que lo de esas 200 queda a favor del cliente. En la otra ya esta descontado de su siguiente factura.
$carteles = Call POST "/facturas" @{ clienteId = $clientes[0]; lineas = @(@{ descripcion = "Cartel de feria"; cantidad = 10; precioUnitario = 12; codigoIva = "IVA21" }) }
$null = Call POST "/cobros" @{ facturaId = $carteles.id; importe = $carteles.total; metodo = "Transferencia" }
$menosCarteles = Call POST "/facturas/$($carteles.id)/rectificar" @{ causa = "ErrorImporte"; motivo = "Llegaron ocho"; lineas = @(@{ descripcion = "Cartel de feria"; cantidad = 8; precioUnitario = 12; codigoIva = "IVA21" }) }
$lona = Call POST "/facturas" @{ clienteId = $clientes[0]; lineas = @(@{ descripcion = "Lona para la entrada"; cantidad = 1; precioUnitario = 90; codigoIva = "IVA21" }) }
$aFavor = [Math]::Round($carteles.total - $menosCarteles.total, 2)
$null = Call POST "/facturas/$($menosCarteles.id)/compensar" @{ facturas = @(@{ facturaId = $lona.id; importe = $aFavor }) }
Paso "2 facturas cobradas que luego bajan: una deja dinero a favor del cliente y lo de la otra ($aFavor EUR) se descuenta de la $($lona.numeroCompleto)"
# Lo que no se cobra: a un hotel ya se le reclamo y se ha recuperado el IVA de una factura, le falta reclamar otra y la ultima aun es reciente; y una tienda acaba de entrar en concurso.
function Hace($dias) { (Get-Date).AddDays(-$dias).ToString("yyyy-MM-dd") }
function VenderA($cliente, $dias, $concepto, $precio) {
    Call POST "/facturas" @{ clienteId = $cliente; fechaEmision = (Hace $dias); diasVencimiento = 30; lineas = @(@{ descripcion = $concepto; cantidad = 1; precioUnitario = $precio; codigoIva = "IVA21" }) }
}
$hotel = (Call POST "/clientes" @{ nombre = "Hotel Mirador del Cabo SA"; nifFiscal = "A28123453"; calle = "Paseo del Faro 1"; codigoPostal = "12598"; poblacion = "Peniscola"; provincia = "Castellon"
    email = "contabilidad@miradordelcabo.example" }).id
$quiebra = (Call POST "/clientes" @{ nombre = "Regalos Turia SL"; nifFiscal = "B98765431"; calle = "Calle de la Paz 14"; codigoPostal = "46003"; poblacion = "Valencia"; provincia = "Valencia"
    email = "hola@regalosturia.example" }).id
$impagada = VenderA $hotel 240 "Folletos de temporada" 1800
$null = VenderA $hotel 205 "Cartas del restaurante" 640
$null = VenderA $hotel 120 "Tarjetones de boda" 310
$null = VenderA $quiebra 75 "Bolsas impresas" 950
$null = Call PUT "/clientes/$quiebra" @{ concurso = @{ fechaAuto = (Hace 35); fechaPublicacion = (Hace 28); juzgado = "Juzgado de lo Mercantil n. 2 de Valencia"; procedimiento = "318/2026"; administrador = "Lucia Ferrer"
    administradorEmail = "concurso.turia@ferrerabogados.example" } }
$null = Call POST "/iva-impagados/reclamaciones" @{ facturaIds = @($impagada.id); fecha = (Hace 60); medio = "Fehaciente"; referencia = "NB20461187"; notas = "Burofax entregado y sin respuesta" }
$recuperada = @((Call POST "/iva-impagados" @{ facturaIds = @($impagada.id); fecha = (Hace 6) }).hechas)[0]
Paso "4 facturas que no se cobran: con la $($recuperada.numero) se ha recuperado el IVA de una, otra se puede recuperar porque el cliente esta en concurso, otra hay que reclamarla y otra aun es reciente"
$null = Call POST "/inventario/salida" @{ productoId = $productos["TARRINA"]; almacenId = $general; cantidad = 250; motivo = "Rotas en la envasadora" }
Paso "modelo 592 del trimestre anterior presentado y pagado y, en este, otra compra en Francia, una devolucion y unas roturas por apuntar, y una venta a Portugal para el A22"
# Y un pedido con mas papel del que hay: en Reposicion sale junto con lo que falta por sus niveles, en una sola compra.
$pedidoVenta = Call POST "/pedidos-venta" @{ clienteId = $clientes[2]; lineas = @(
    @{ productoId = $papel; cantidad = 30 }, @{ productoId = $productos["LIBRO"]; cantidad = 4 }) }
$null = Call POST "/pedidos-venta/$($pedidoVenta.id)/confirmar"
Paso "pedido $($pedidoVenta.numeroCompleto) confirmado: falta papel para servirlo"
# Dos entregas con mercancia peligrosa: de la primera sale su carta de porte (960 puntos: no llega a pedir todo el ADR) y la segunda
# esta sin ella, en "Desde albaranes".
function Servir($lineasPedido, $transporte, $cliente = 2) {
    $p = Call POST "/pedidos-venta" @{ clienteId = $clientes[$cliente]; lineas = $lineasPedido }
    $null = Call POST "/pedidos-venta/$($p.id)/confirmar"
    $entrega = @{ lineas = @($p.lineas | ForEach-Object { @{ lineaPedidoId = $_.id; cantidad = $_.cantidad } }); transportistaId = $tba; transportistaNombre = "Transportes Bajo Aragon SL"; portes = "Pagados" }
    foreach ($k in $transporte.Keys) { $entrega[$k] = $transporte[$k] }
    return Call POST "/pedidos-venta/$($p.id)/entregar" $entrega
}
$conCarta = Servir @(@{ productoId = $fungicida; cantidad = 48 }, @{ productoId = $esmalte; cantidad = 10 }, @{ productoId = $productos["LIBRO"]; cantidad = 2 }) @{ matricula = "7310 JHL"; conductor = "Javier Lahoz Pina" }
$carta = Call POST "/cartas-porte" @{ albaranId = $conCarta.id; observaciones = "Descargar en la zona de fitosanitarios." }
$sinCarta = Servir @(@{ productoId = $esmalte; cantidad = 6 }, @{ productoId = $fungicida; cantidad = 8 }) @{}
Paso "albaran $($conCarta.numeroCompleto) con su carta de porte $($carta.numeroCompleto), y el $($sinCarta.numeroCompleto), que esta sin ella"
# Un reparto: en el mismo camion van dos albaranes de clientes distintos y lo de una factura que se entrega sin albaran.
$camion = @{ matricula = "7310 JHL"; conductor = "Javier Lahoz Pina" }
$parada1 = Servir @(@{ productoId = $productos["LIBRO"]; cantidad = 3 }, @{ productoId = $esmalte; cantidad = 2 }) $camion
$parada2 = Servir @(@{ productoId = $productos["TARRINA"]; cantidad = 500 }) $camion 3
$parada3 = Call POST "/facturas" @{ clienteId = $clientes[4]; lineas = @(@{ productoId = $productos["LIBRO"]; cantidad = 2 }) }
$reparto = Call POST "/cartas-porte" @{ observaciones = "Llamar al llegar a cada parada."
    envios = @(@{ albaranId = $parada1.id }, @{ albaranId = $parada2.id }, @{ facturaId = $parada3.id }) }
Paso "carta de porte $($reparto.numeroCompleto) de un reparto con $(@($reparto.envios).Count) envios: dos albaranes y una factura sin albaran"
# La trazabilidad de un lote de principio a fin: del zumo se hacen packs con su propio lote y al bar le llega de los dos. Otro
# lote, que ha entrado a prueba, espera su analisis y mientras no se sirve.
$pack = (Call POST "/productos" @{ nombre = "Pack de 6 zumos de naranja"; referencia = "ZUMO-PACK6"; clase = "ProductoTerminado"; unidad = "pack"; precioUnitario = 13.2
    codigoIva = "IVA10"; controlarStock = $true; seguimiento = "Lote"; diasMinimosVida = 30; pesoNeto = 6.24 }).id
$null = Call PUT "/productos/$pack/composicion" @{ tipo = "Fabricacion"; costeSegunComponentes = $true; componentes = @(@{ componenteId = $zumo; cantidad = 6 }) }
$null = Call POST "/inventario/montaje" @{ productoId = $pack; cantidad = 3; almacenId = $general; ubicacionId = $sitios["B-01"].ubicacionId; lote = "PK-001"
    caducidad = (Get-Date).AddDays(170).ToString("yyyy-MM-dd"); otrosCostes = 2.4 }
$pedidoBar = Call POST "/pedidos-venta" @{ clienteId = $clientes[3]; lineas = @(@{ productoId = $zumo; cantidad = 12 }, @{ productoId = $pack; cantidad = 2 }) }
$null = Call POST "/pedidos-venta/$($pedidoBar.id)/confirmar"
$alBar = Call POST "/pedidos-venta/$($pedidoBar.id)/entregar" @{ lineas = @($pedidoBar.lineas | ForEach-Object { @{ lineaPedidoId = $_.id; cantidad = $_.cantidad } }) }
$null = Call POST "/inventario/entrada" @{ productoId = $zumo; almacenId = $general; ubicacionId = $sitios["B-01"].ubicacionId; cantidad = 48; costeUnitario = 1.3; lote = "ZN-0601"
    motivo = "Partida a prueba" }
$aPrueba = (Call GET "/inventario/lotes?texto=ZN-0601").lotes[0].id
$null = Call POST "/inventario/lotes/bloquear" @{ lotes = @($aPrueba); tipo = "Cuarentena"; motivo = "A la espera del analisis de residuos"; hasta = (Get-Date).AddDays(10).ToString("yyyy-MM-dd") }
Paso "packs hechos con uno de los lotes de zumo, servidos al bar en el $($alBar.numeroCompleto), y un lote en cuarentena"
# Lo que se mueve sin comprar ni vender, con su documento: lo que ya habia al empezar, una rotura, lo caducado que se tira, lo que gasta la oficina, lo
# que se corrige al contar y unas muestras aun en borrador. Queda un lote caducado por dar de baja.
$motivos = @{}
foreach ($m in (Call GET "/inventario/motivos")) { $motivos[$m.codigo] = $m.id }
function Documento($tipo, $motivo, $lineas, $mas = @{}, $registrar = $true) {
    $cuerpo = @{ tipo = $tipo; almacenId = $general; motivoId = $motivos[$motivo]; lineas = @($lineas); registrar = $registrar }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    return Call POST "/inventario/documentos" $cuerpo
}
$nevera = $sitios["B-01"].ubicacionId
$null = Documento "Entrada" "INICIAL" @(
    @{ productoId = $zumo; ubicacionId = $nevera; cantidad = 18; lote = "ZN-0288"; caducidad = (Get-Date).AddDays(-5).ToString("yyyy-MM-dd"); costeUnitario = 1.2 },
    @{ productoId = $zumo; ubicacionId = $nevera; cantidad = 6; lote = "ZN-0301"; caducidad = (Get-Date).AddDays(-1).ToString("yyyy-MM-dd"); costeUnitario = 1.2 }) @{ persona = "Rosa, del almacen" }
$null = Documento "Salida" "CADUCADO" @(@{ productoId = $zumo; ubicacionId = $nevera; cantidad = 18; lote = "ZN-0288"; exacta = $true }) @{ persona = "Gestor de residuos"; referencia = "DI-2291" }
$null = Documento "Salida" "ROTURA" @(@{ productoId = $esmalte; cantidad = 1 }, @{ productoId = $productos["TARRINA"]; cantidad = 40 }) @{ observaciones = "Cayo un pale al descargar el camion." }
$null = Documento "Consumo" "CONSUMO" @(@{ productoId = $papel; cantidad = 3 }, @{ productoId = $esmalte; cantidad = 1; observaciones = "Pintar la puerta del muelle" }) @{ centroCosteId = $centros["ADM"]; persona = "Laura, de administracion" }
$sitioPapel = @((Call GET "/inventario/stock/producto/$papel") | Where-Object { $_.almacenId -eq $general -and $_.cantidad -gt 1 })[0]
$null = Documento "Regularizacion" "INVENTARIO" @(@{ productoId = $papel; ubicacionId = $sitioPapel.ubicacionId; lote = $sitioPapel.lote; cantidad = $sitioPapel.cantidad - 1 }) @{ persona = "Rosa, del almacen" }
$null = Documento "Salida" "MUESTRA" @(@{ productoId = $zumo; cantidad = 6 }, @{ productoId = $productos["LIBRO"]; cantidad = 1 }) @{ observaciones = "Para la feria de enero." } $false
Paso "5 documentos de almacen registrados (existencias iniciales, caducado, rotura, consumo y recuento) y unas muestras en borrador"
# Tres viajes a la tienda: uno recibido con dos libros mojados, que se dan de baja; otro que sigue de camino, y el siguiente, preparado.
$viaje = Documento "Traspaso" "REPONER" @(@{ productoId = $productos["LIBRO"]; cantidad = 6 }, @{ productoId = $papel; cantidad = 4 }) @{
    almacenDestinoId = $tienda; recepcionAparte = $true; transportistaId = $tba; matricula = "7310 JHL"; bultos = 2; persona = "Javier Lahoz Pina" }
$mojados = 2
$llega = @()
foreach ($l in $viaje.lineas) {
    if ($l.productoId -eq $productos["LIBRO"] -and $mojados -gt 0) { $llega += @{ lineaId = $l.id; cantidad = $l.cantidad - $mojados; falta = "SeDaDeBaja" }; $mojados = 0 }
    else { $llega += @{ lineaId = $l.id; cantidad = $l.cantidad } }
}
$null = Call POST "/inventario/documentos/$($viaje.id)/recibir" @{ persona = "Sofia, de la tienda"; motivoId = $motivos["ROTURA"]; observaciones = "Dos libros llegaron mojados."; lineas = $llega }
$null = Documento "Traspaso" "REPONER" @(@{ productoId = $zumo; cantidad = 12 }) @{ almacenDestinoId = $tienda; recepcionAparte = $true; bultos = 2; persona = "Rosa, del almacen" }
$null = Documento "Traspaso" "REPONER" @(@{ productoId = $papel; cantidad = 2 }) @{ almacenDestinoId = $tienda; recepcionAparte = $true } $false
Paso "3 traspasos a la tienda: uno recibido con dos libros mojados, uno en camino y otro sin enviar"
# Lo apartado: a un pedido del bar se le da el lote del que probo, y a mano se guardan unos zumos para la feria y dos libros para un cliente.
$zumosBar = Call POST "/pedidos-venta" @{ clienteId = $clientes[3]; almacenId = $general; lineas = @(@{ productoId = $zumo; cantidad = 10 }) }
$null = Call POST "/pedidos-venta/$($zumosBar.id)/confirmar"
$delBar = @((Call GET "/inventario/reservas?productoId=$zumo").reservas | Where-Object { $_.origenId -eq $zumosBar.id })[0]
$enGeneral = @((Call GET "/inventario/disponibilidad/$zumo").porAlmacen | Where-Object { $_.almacenId -eq $general })[0]
$hueco = @($enGeneral.huecos | Where-Object { $_.estado -eq "Servible" -and $_.lote } | Sort-Object -Property cantidad -Descending)[0]
$null = Call PUT "/inventario/reservas/$($delBar.id)" @{ almacenId = $general; ubicacionId = $hueco.ubicacionId; lote = $hueco.lote; cantidad = [Math]::Min(6, $hueco.cantidad)
    referencia = $delBar.referencia; clienteId = $clientes[3]; dejarResto = $true }
$null = Call POST "/inventario/reservas" @{ productoId = $zumo; almacenId = $general; cantidad = 6; referencia = "Feria de enero"; venceEl = (Get-Date).AddDays(20).ToString("yyyy-MM-dd")
    observaciones = "Para dar a probar en el puesto" }
$null = Call POST "/inventario/reservas" @{ productoId = $productos["LIBRO"]; almacenId = $tienda; cantidad = 2; referencia = "Los recoge el viernes"; clienteId = $clientes[2]
    venceEl = (Get-Date).AddDays(4).ToString("yyyy-MM-dd") }
Paso "reservas: el lote $($hueco.lote) de zumo para el pedido $($zumosBar.numeroCompleto), y dos hechas a mano con su fecha"
# Lo que se cuenta: la tienda, ya regularizada (falta un libro); el papel del general, pendiente de revisar, y la nevera, a medio contar y a ciegas.
$deTienda = Call POST "/inventario/recuentos" @{ almacenId = $tienda; descripcion = "Inventario de la tienda" }
$falta = @($deTienda.detalle | Where-Object { $_.productoId -eq $productos["LIBRO"] -and $_.stockTeorico -gt 0 })[0].id
$contado = @()
foreach ($l in $deTienda.detalle) {
    if ($l.id -eq $falta) { $contado += @{ lineaId = $l.id; cantidad = $l.stockTeorico - 1; observaciones = "Falta el del escaparate" } }
    else { $contado += @{ lineaId = $l.id; cantidad = $l.stockTeorico } }
}
$null = Call PUT "/inventario/recuentos/$($deTienda.id)/conteo" @{ lineas = $contado }
$null = Call POST "/inventario/recuentos/$($deTienda.id)/contado"
$null = Call POST "/inventario/recuentos/$($deTienda.id)/aplicar"
$porRevisar = Call POST "/inventario/recuentos" @{ almacenId = $general; articulos = @($papel, $esmalte) }
$contado = @()
$n = 0
foreach ($l in $porRevisar.detalle) {
    $de = if ($n -eq 0) { 2 } elseif ($n -eq 1) { -1 } else { 0 }
    $contado += @{ lineaId = $l.id; cantidad = [Math]::Max(0, $l.stockTeorico + $de) }
    $n++
}
$null = Call PUT "/inventario/recuentos/$($porRevisar.id)/conteo" @{ lineas = $contado }
$null = Call POST "/inventario/recuentos/$($porRevisar.id)/contado"
$deNevera = Call POST "/inventario/recuentos" @{ almacenId = $general; descripcion = "Nevera"; ubicacionDesde = "B-01"; ubicacionHasta = "B-01"; ciego = $true }
$null = Call PUT "/inventario/recuentos/$($deNevera.id)/conteo" @{ lineas = @(@{ lineaId = $deNevera.detalle[0].id; cantidad = 5 }) }
Paso "3 recuentos: el de la tienda, regularizado; uno por revisar, y el de la nevera, a ciegas y a medias"
# Mas packs, con su orden: salen los zumos y cada pack entra a lo que ha costado, con la mano de obra.
$orden = (Call POST "/produccion/ordenes" @{ productoId = $pack; cantidad = 2; almacenId = $general }).id
$null = Call POST "/produccion/ordenes/$orden/iniciar"
$null = Call POST "/produccion/ordenes/$orden/terminar" @{ lotes = @(@{ codigo = "PK-002"; caducidad = (Get-Date).AddDays(165).ToString("yyyy-MM-dd") }); otrosCostes = 1.8 }
Paso "1 orden de fabricacion terminada, con lo que ha costado cada unidad"
# Albaranes en todos sus estados. Al ayuntamiento se le lleva el menu del comedor cada semana: dos entregas (del mismo mes) ya van en una factura y otras dos
# esperan la siguiente; una mas, hecha sin pedido, lleva un pack sin precio. A Talleres Ebro se le ha facturado una parte y se le anula uno que no era
# suyo, y la sesion de prueba de Nebula no se cobra. El bar pide sus albaranes con precios, y en uno se lleva parte de dos pedidos, con su lote, el
# film de su presupuesto y un paquete de papel que pidio al cargar.
# El bar quiere todo lo que pide en un solo albaran y una factura por pedido cada semana; Talleres Ebro, un albaran por pedido y una factura por cada
# numero de pedido suyo.
$null = Call PUT "/clientes/$($clientes[3])" @{ albaranValorado = $true; agrupacionAlbaran = "Juntos"; agrupacionFactura = "PorPedido"; periodicidadFactura = "Semanal" }
$null = Call PUT "/clientes/$($clientes[2])" @{ agrupacionAlbaran = "UnoPorPedido"; agrupacionFactura = "PorReferencia" }
function Pedir([int]$cliente, $lineasPedido, $referencia = $null, [int]$hace = 0) {
    $p = Call POST "/pedidos-venta" @{ clienteId = $clientes[$cliente]; fecha = (Get-Date).AddDays(-$hace).ToString("yyyy-MM-dd"); referencia = $referencia; lineas = @($lineasPedido) }
    $null = Call POST "/pedidos-venta/$($p.id)/confirmar"
    return $p
}
function Entregar([int]$cliente, $lineasPedido, [int]$hace = 0, $mas = @{}) {
    $p = Pedir $cliente $lineasPedido $mas["referencia"] $hace
    $entrega = @{ lineas = @($p.lineas | ForEach-Object { @{ lineaPedidoId = $_.id; cantidad = $_.cantidad } }); fecha = (Get-Date).AddDays(-$hace).ToString("yyyy-MM-dd") }
    foreach ($k in $mas.Keys) { if ($k -ne "referencia") { $entrega[$k] = $mas[$k] } }
    return Call POST "/pedidos-venta/$($p.id)/entregar" $entrega
}
$comedor = @{ direccionEnvio = "Comedor escolar, avenida de Aragon 12, 44600 Alcaniz"; referencia = "Expte. 114/COM" }
$semanas = @(foreach ($s in @(@(85, 21), @(92, 14), @(88, 7), @(90, 2))) { Entregar 4 @(@{ productoId = $productos["MENU"]; cantidad = $s[0] }) ([Math]::Min($s[1], (Get-Date).Day - 1)) $comedor })
$junta = Call POST "/albaranes-venta/facturar" @{ albaranIds = @($semanas[0].id, $semanas[1].id) }
$null = Call POST "/albaranes-venta" @{ clienteId = $clientes[4]; fecha = (Get-Date).AddDays(-[Math]::Min(1, (Get-Date).Day - 1)).ToString("yyyy-MM-dd"); notasInternas = "El precio del pack se acuerda con Intervencion."
    lineas = @(@{ productoId = $productos["PACK-BIENV"]; cantidad = 6; sinPrecio = $true }, @{ productoId = $productos["MENU"]; cantidad = 6 }) }
$parte = Entregar 2 @(@{ productoId = $productos["LOTE-FORM"]; cantidad = 10 }) 6 @{ referencia = "PC-2291" }
$null = Call POST "/albaranes-venta/facturar" @{ albaranIds = @($parte.id); lineas = @(@{ lineaAlbaranId = $parte.lineas[0].id; cantidad = 4 }) }
$equivocado = Entregar 2 @(@{ productoId = $productos["LIBRO"]; cantidad = 1 }) 3
$null = Call POST "/albaranes-venta/$($equivocado.id)/anular" @{ motivo = "Se apunto a otro cliente" }
$muestra = Entregar 0 @(@{ productoId = $productos["CURSO"]; cantidad = 1 }) 12
$null = Call POST "/albaranes-venta/$($muestra.id)/cerrar" @{ motivo = "Sesion de prueba, no se cobra" }
Paso "8 albaranes mas: 2 del ayuntamiento en la factura $($junta.numeroCompleto), uno facturado en parte, uno sin precio, uno cerrado sin factura y uno anulado"
$zumosPedidos = Pedir 3 @(@{ productoId = $zumo; cantidad = 12 })
$packsPedidos = Pedir 3 @(@{ productoId = $pack; cantidad = 1 }, @{ productoId = $zumo; cantidad = 6 })
$delPresupuesto = @((Call GET "/presupuestos/$($oferta.id)").lineas | Where-Object { $_.productoId -eq $film })[0].id
$varios = Call POST "/albaranes-venta" @{ clienteId = $clientes[3]; referencia = "Reparto de la manana"; lineas = @(
    @{ pedidoId = $zumosPedidos.id; lineaPedidoId = $zumosPedidos.lineas[0].id; cantidad = 8; lote = "ZN-0533" },
    @{ pedidoId = $packsPedidos.id; lineaPedidoId = $packsPedidos.lineas[0].id; cantidad = 1; lote = "PK-002" },
    @{ presupuestoId = $oferta.id; lineaPresupuestoId = $delPresupuesto; cantidad = 2 }, @{ productoId = $papel; cantidad = 1 }) }
Paso "albaran $($varios.numeroCompleto) al bar con lo de dos pedidos, su presupuesto y algo suelto; le quedan 4 zumos de uno y 6 del otro"
# Lo que devuelven los clientes: el bar, unos zumos ya facturados, que se apartan y se le abonan; un ticket del mostrador, que falta por abonar; y una editorial, que
# aun no ha llegado y de la que una parte no estaba facturada.
$causas = @{}; foreach ($m in (Call GET "/motivos-incidencia")) { $causas[$m.codigo] = $m.id }
$null = Call POST "/albaranes-venta/facturar" @{ albaranIds = @($alBar.id) }
$zumosMalos = Call POST "/devoluciones-venta" @{ motivoId = $causas["DEFECTO"]; explicacion = "Tres botellas hinchadas"; referencia = "Marisa, por telefono"
    lineas = @(@{ albaranId = $alBar.id; lineaAlbaranId = $alBar.lineas[0].id; cantidad = 3 }) }
$abonadaCon = @((Call POST "/devoluciones-venta/$($zumosMalos.id)/abonar" @{ motivo = "Botellas defectuosas" }).abonos)[0]
$ticketLibros = Call POST "/tickets" @{ lineas = @(@{ productoId = $productos["LIBRO"]; descripcion = "Libro"; cantidad = 2; precioUnitario = 18.5; codigoIva = "IVA4" }) }
$delMostrador = Call POST "/devoluciones-venta" @{ motivoId = $causas["NOQUIERE"]; lineas = @(@{ facturaId = $ticketLibros.id; lineaFacturaId = $ticketLibros.lineas[0].id; cantidad = 1 }) }
$porLlegar = Call POST "/devoluciones-venta" @{ motivoId = $causas["SOBRA"]; recibida = $false; transportistaId = $tba; bultos = 1; referencia = "RMA-2291"
    lineas = @(@{ albaranId = $parte.id; lineaAlbaranId = $parte.lineas[0].id; cantidad = 7 }) }
Paso "3 devoluciones: la $($zumosMalos.numeroCompleto) del bar, abonada con la $($abonadaCon.numero); la $($delMostrador.numeroCompleto) de un ticket, por abonar, y la $($porLlegar.numeroCompleto), que esta por llegar"
# Lo que reclaman: el bar, un paquete de papel mojado, que se le repone, y un precio que no es el que recuerda, al que se le dice que no; el ayuntamiento, unos menus
# que no llegaron, reconocidos en parte y por abonar; y una editorial, un retraso que nadie ha contestado todavia y ya esta fuera de plazo.
function Reclamar([int]$cliente, [string]$motivo, [string]$descripcion, $lineasReclamadas = @(), [int]$hace = 0, $mas = @{}) {
    $cuerpo = @{ clienteId = $clientes[$cliente]; motivoId = $causas[$motivo]; descripcion = $descripcion; fecha = (Get-Date).AddDays(-$hace).ToString("yyyy-MM-dd"); lineas = @($lineasReclamadas) }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    return Call POST "/reclamaciones-venta" $cuerpo
}
$quien = @((Call GET "/reclamaciones-venta/opciones").responsables)[0].id
$dePapel = @($varios.lineas | Where-Object { $_.productoId -eq $papel })[0]
$mojado = Reclamar 3 "ROTURA" "El paquete de papel llego mojado y no se puede usar." @(@{ albaranId = $varios.id; lineaAlbaranId = $dePapel.id; cantidad = 1 }) 0 @{ canal = "Telefono"; contacto = "Marisa, desde la barra"; responsableId = $quien }
$null = Call POST "/reclamaciones-venta/$($mojado.id)/resolver" @{ acepta = $true; respuesta = "Sentimos lo ocurrido. Le mandamos otro paquete con el proximo reparto, sin coste."
    lineas = @(@{ lineaId = $mojado.lineas[0].id; compensacion = "Reposicion"; cantidad = 1 }) }
$otroPapel = @((Call POST "/reclamaciones-venta/$($mojado.id)/reponer" @{}).hechas)[0]
$caro = Reclamar 3 "PRECIO" "Dice que el zumo le salia mas barato el ano pasado." @(@{ albaranId = $alBar.id; lineaAlbaranId = $alBar.lineas[0].id; cantidad = 2 }) 0 @{ canal = "Comercial"; contacto = "Marisa" }
$null = Call POST "/reclamaciones-venta/$($caro.id)/resolver" @{ acepta = $false; respuesta = "El precio es el de la tarifa vigente, que le enviamos en enero. No hay diferencia que abonar." }
$menus = Reclamar 4 "FALTA" "Del reparto faltaban doce menus. Tuvieron que comprarlos fuera." @(@{ albaranId = $semanas[1].id; lineaAlbaranId = $semanas[1].lineas[0].id; cantidad = 12 }) ([Math]::Min(9, (Get-Date).Day - 1)) @{
    canal = "Correo"; contacto = "Intervencion"; referencia = "Reg. 2291/E"; responsableId = $quien; notasInternas = "El conductor recuerda haber descargado todas las cajas. Hay foto del muelle." }
$null = Call POST "/reclamaciones-venta/$($menus.id)/apuntes" @{ texto = "Hablado con cocina: salieron ocho menus de menos." }
$null = Call POST "/reclamaciones-venta/$($menus.id)/resolver" @{ acepta = $true; respuesta = "Hemos comprobado que faltaron ocho menus. Se los abonamos."
    lineas = @(@{ lineaId = $menus.lineas[0].id; compensacion = "Abono"; importe = [Math]::Round($menus.lineas[0].importeReclamado * 8 / 12, 2) }) }
$tarde = Reclamar 2 "RETRASO" "El curso empezo sin los lotes de formacion: llegaron dos dias despues de lo acordado." @(@{ albaranId = $parte.id; lineaAlbaranId = $parte.lineas[0].id; cantidad = 10; importe = 0 }) 5 @{
    canal = "EnPersona"; contacto = "Compras"; referencia = "PC-2291"; contestarAntesDe = (Get-Date).AddDays(-2).ToString("yyyy-MM-dd") }
Paso "4 reclamaciones: la $($mojado.numeroCompleto), repuesta con el albaran $($otroPapel.numero); la $($caro.numeroCompleto), a la que se dice que no; la $($menus.numeroCompleto), por abonar, y la $($tarde.numeroCompleto), sin contestar y fuera de plazo"
# Pedidos con su dia de entrega, para "Entregar pedidos en bloque": el del bar era para ayer; de tarrinas piden dos clientes mas de lo que hay, asi que
# el segundo se queda con lo que sobre, y el del ayuntamiento es para la semana que viene.
function Para([int]$cliente, [int]$dias, $lineasPedido, $mas = @{}) {
    $cuerpo = @{ clienteId = $clientes[$cliente]; fecha = (Get-Date).AddDays(-3).ToString("yyyy-MM-dd"); fechaEntrega = (Get-Date).AddDays($dias).ToString("yyyy-MM-dd"); lineas = @($lineasPedido); confirmar = $true }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    $p = Call POST "/pedidos-venta" $cuerpo
    Call GET "/pedidos-venta/$($p.id)"
}
$null = Call PUT "/pedidos-venta/$($zumosPedidos.id)/fecha-entrega" @{ fecha = (Get-Date).ToString("yyyy-MM-dd") }
$null = Para 3 -1 @(@{ productoId = $papel; cantidad = 2 }, @{ productoId = $zumo; cantidad = 6 }) @{ solicitadoPor = "Marisa, desde la barra"; via = "Telefono"; urgente = $true
    notasInternas = "Entregar antes de las 11: a mediodia no pueden atender." }
$tarrina = $productos["TARRINA"]
$hayTarrinas = [int][Math]::Floor((Call GET "/inventario/disponibilidad/$tarrina").disponibleTotal)
$null = Para 2 0 @(@{ productoId = $tarrina; cantidad = [Math]::Max(1, $hayTarrinas - 120) }, @{ productoId = $productos["LIBRO"]; cantidad = 1 }) @{ referencia = "PC-2304"; solicitadoPor = "Compras"; via = "Email" }
$null = Para 0 0 @(@{ productoId = $tarrina; cantidad = 200 }) @{ via = "Comercial" }
$null = Para 4 7 @(@{ productoId = $productos["MENU"]; cantidad = 95 }) $comedor
Paso "4 pedidos con su dia de entrega: uno de ayer, dos de hoy que piden mas tarrinas de las que hay y otro para la semana que viene"
# Otro a medio apuntar, que paga distinto de lo que dice su ficha, y uno del que se entrego casi todo y el resto ya no lo quieren.
$null = Para 2 5 @(@{ productoId = $papel; cantidad = 12 }, @{ productoId = $esmalte; cantidad = 6 }) @{ confirmar = $false; solicitadoPor = "Jorge, del taller"; via = "WhatsApp"; formaPagoId = $formas.efectivo
    observaciones = "Recogen ellos en el almacen." }
$corto = Para 2 0 @(@{ productoId = $papel; cantidad = 20 }) @{ referencia = "PC-2288"; via = "Mostrador" }
$null = Call POST "/pedidos-venta/$($corto.id)/entregar" @{ lineas = @(@{ lineaPedidoId = $corto.lineas[0].id; cantidad = 18 }) }
$null = Call POST "/pedidos-venta/$($corto.id)/dar-por-servido" @{ motivo = "Con 18 les basta" }
Paso "un pedido en borrador que se cobrara al contado y el $($corto.numeroCompleto), servido con 18 de 20 y el resto dado por servido"
# Cargos y abonos: los que se aplican siempre (la ecotasa, dentro del precio; la gestion, a la hosteleria y aparte) y un presupuesto con los suyos.
$null = Call POST "/parametros/cargos-defecto" @{ concepto = "Ecotasa"; valor = 0.05; calculo = "PorKilo"; destino = "EnElPrecio"; orden = 10 }
$null = Call POST "/parametros/cargos-defecto" @{ concepto = "Gastos de gestion"; valor = 2; codigoIva = "IVA21"; destino = "Aparte"; orden = 20; ambito = "TipoCliente"; tipoClienteDestino = "Hosteleria" }
$conPortes = Call POST "/presupuestos" @{ clienteId = $clientes[2]; diasValidez = 15; omitirCargosDefecto = $true; cabecera = @{ portes = "Pagados"; observaciones = "Precios con el transporte incluido." }
    lineas = @(@{ productoId = $esmalte; cantidad = 40 }, @{ productoId = $papel; cantidad = 20 }); cargos = @(
        @{ concepto = "Ecotasa"; valor = 0.05; calculo = "PorKilo"; destino = "EnElPrecio"; porDefecto = $true },
        @{ concepto = "Transporte"; valor = 90; calculo = "Importe"; destino = "EnElPrecio"; reparto = "PorKilos"; acreedorId = $acreedorTba },
        @{ concepto = "Seguro de la mercancia"; valor = 1; calculo = "Porcentaje"; destino = "SoloCoste" },
        @{ concepto = "Envases"; valor = 0.5; codigoIva = "IVA21"; calculo = "PorBulto"; destino = "Aparte" }) }
Paso "2 cargos que se aplican siempre y el presupuesto $($conPortes.numeroCompleto) con el transporte en el precio, los envases aparte y el seguro como coste"
# Uno guardado para elegirlo, con su cuenta y el transportista al que se le paga, y dos ventas que lo llevan: una ya facturada y otra solo entregada.
$null = Call POST "/parametros/cargos-defecto" @{ concepto = "Portes urgentes"; valor = 38; codigoIva = "IVA21"; destino = "Aparte"; orden = 30; ambito = "AMano"; cuenta = "75900001"
    acreedorId = $acreedorTba; sinComision = $true }
$urgentes = @{ concepto = "Portes urgentes"; valor = 38; codigoIva = "IVA21"; destino = "Aparte"; cuenta = "75900001"; acreedorId = $acreedorTba; sinComision = $true }
$conAcreedor = Call POST "/facturas" @{ clienteId = $clientes[2]; omitirCargosDefecto = $true; lineas = @(@{ productoId = $papel; cantidad = 30 }); cargos = @(
        $urgentes, @{ concepto = "Mediacion"; valor = 2; calculo = "Porcentaje"; destino = "SoloCoste"; acreedorId = $acreedorAgente }) }
$porFacturar = Call POST "/albaranes-venta" @{ clienteId = $clientes[2]; omitirCargosDefecto = $true; lineas = @(@{ productoId = $esmalte; cantidad = 6 }); cargos = @(
        @{ concepto = "Transporte"; valor = 24; calculo = "Importe"; destino = "EnElPrecio"; acreedorId = $acreedorTba }) }
Paso "los portes urgentes, guardados para elegirlos, y lo que se debe por ellos al transportista en $($conAcreedor.numeroCompleto) y en $($porFacturar.numeroCompleto), sin facturar"
# El transportista factura los portes urgentes, algo mas caros de lo previsto. Lo del albaran queda pendiente de su factura.
$dePortes = @((Call POST "/compras/facturas/lineas" @{ proveedorId = $acreedorTba; conceptos = @(
            @{ origen = "Factura"; documentoId = $conAcreedor.id; fecha = "$($conAcreedor.fechaEmision)".Substring(0, 10); concepto = "Portes urgentes"; destino = "Aparte" }) }).lineas)[0]
$delTransportista = Call POST "/compras/facturas" @{ proveedorId = $acreedorTba; numeroFacturaProveedor = "TBA-2207"; fechaFactura = $hoyCompras.ToString("yyyy-MM-dd"); lineas = @(
        @{ descripcion = $dePortes.descripcion; cantidad = 1; precioUnitario = 41.5; codigoIva = "IVA21"; cuenta = "624"
            liquida = @($dePortes.liquida | ForEach-Object { @{ origen = $_.origen; documentoId = $_.documentoId; fecha = $_.fecha; concepto = $_.concepto; destino = $_.destino } }) }) }
Paso "factura $($delTransportista.numeroCompleto) del transportista, que liquida los portes urgentes de $($conAcreedor.numeroCompleto)"
# Por linea: la impresion del logotipo es solo del papel y el descuento, solo del esmalte; los portes, de todo el pedido.
$porLinea = Call POST "/pedidos-venta" @{ clienteId = $clientes[2]; confirmar = $true; omitirCargosDefecto = $true; referencia = "Oficina nave 2"
    lineas = @(@{ productoId = $papel; cantidad = 50 }, @{ productoId = $esmalte; cantidad = 10 }); cargos = @(
        @{ concepto = "Impresion del logotipo"; valor = 0.35; calculo = "PorUnidad"; destino = "Aparte"; linea = 1 },
        @{ concepto = "Preparacion de la plancha"; valor = 25; destino = "Aparte"; linea = 1 },
        @{ concepto = "Descuento de campana"; valor = 5; calculo = "Porcentaje"; esAbono = $true; destino = "Aparte"; linea = 2 },
        @{ concepto = "Portes"; valor = 18; codigoIva = "IVA21"; destino = "Aparte" }) }
Paso "el pedido $($porLinea.numeroCompleto), con conceptos adicionales de una linea y los portes de todo el documento"
# Un suplido: la tasa que se pago en nombre del cliente se le cobra tal cual, sin IVA y fuera de la base.
$conSuplido = Call POST "/facturas" @{ clienteId = $clientes[2]; omitirCargosDefecto = $true; referencia = "Reforma nave 1"
    lineas = @(@{ productoId = $esmalte; cantidad = 12 }, @{ descripcion = "Gestion de la licencia de obra"; cantidad = 1; precioUnitario = 90; codigoIva = "IVA21" })
    cargos = @(@{ concepto = "Tasa municipal de la licencia de obra"; valor = 64.2; destino = "Suplido"; justificante = "Liquidacion 2026/1187" }) }
Paso "la $($conSuplido.numeroCompleto), con la tasa de la licencia que se pago por el cliente"

# Presupuestos en cada estado: uno que va por la segunda version, otro que caduca pasado manana, uno caducado, uno rechazado, y uno aceptado del que ha salido
# su pedido.
function Ofrecer([int]$cliente, [int]$hace, [int]$dias, $lineasOferta, $cabecera = @{}) {
    $dia = (Get-Date).AddDays(-$hace)
    if (-not $cabecera.ContainsKey("portes")) { $cabecera["portes"] = "Pagados" }
    Call POST "/presupuestos" @{ clienteId = $clientes[$cliente]; fecha = $dia.ToString("yyyy-MM-dd"); validez = $dia.AddDays($dias).ToString("yyyy-MM-dd"); lineas = @($lineasOferta); cabecera = $cabecera }
}
$reforma = Ofrecer 2 9 30 @(@{ productoId = $esmalte; cantidad = 60 }, @{ productoId = $papel; cantidad = 30 }) @{ referencia = "Reforma nave 2"; atencionDe = "Jorge Ebro"
    plazoEntrega = "10 dias desde que lo confirmen"; formaPagoId = $formas.efectivo }
$null = Call POST "/presupuestos/$($reforma.id)/enviado"
$segunda = Call POST "/presupuestos/$($reforma.id)/version"
$null = Call PUT "/presupuestos/$($segunda.id)" @{ clienteId = $clientes[2]; lineas = @(@{ productoId = $esmalte; cantidad = 80 }, @{ productoId = $papel; cantidad = 30 })
    cargos = @(@{ concepto = "Descuento por toda la obra"; valor = 4; calculo = "Porcentaje"; esAbono = $true; codigoIva = "IVA21"; destino = "Aparte" }) }
$null = Call POST "/presupuestos/$($segunda.id)/enviado"
$pronto = Ofrecer 4 13 15 @(@{ productoId = $productos["MENU"]; cantidad = 400 }) @{ atencionDe = "Intervencion"; plazoEntrega = "Cada lunes del trimestre"; referencia = "Expte. 131/COM" }
$null = Call POST "/presupuestos/$($pronto.id)/enviado"
$null = Call PUT "/presupuestos/$($pronto.id)/seguimiento" @{ notasInternas = "Lo ven en la mesa del jueves; llamar el viernes." }
$caducado = Ofrecer 0 40 15 @(@{ productoId = $productos["CURSO"]; cantidad = 2 })
$null = Call POST "/presupuestos/$($caducado.id)/enviado"
$caro = Ofrecer 3 20 30 @(@{ productoId = $papel; cantidad = 48 })
$null = Call POST "/presupuestos/$($caro.id)/enviado"
$null = Call POST "/presupuestos/$($caro.id)/rechazar" @{ motivo = "Lo compran mas barato en el cash" }
$aceptado = Ofrecer 2 6 30 @(@{ productoId = $productos["LIBRO"]; cantidad = 4 }) @{ referencia = "Biblioteca del taller" }
$null = Call POST "/presupuestos/$($aceptado.id)/enviado"
$salido = Call POST "/pedidos-venta/desde-presupuesto" @{ presupuestoId = $aceptado.id; fechaEntrega = (Get-Date).AddDays(4).ToString("yyyy-MM-dd"); referencia = "PC-2310"; confirmar = $true }
Paso "5 presupuestos mas: el $($segunda.numeroCompleto), uno que caduca pasado manana, uno caducado, uno rechazado y el $($aceptado.numeroCompleto), del que ha salido el pedido $($salido.numeroCompleto)"

# Lo que se acepta por partes: uno con la mitad en un pedido, que espera el resto, y otro del que el cliente ya no quiere lo que falta.
function Pedir([int]$cliente, $oferta, $cuanto, [string]$referencia) {
    $lineasPedir = @($oferta.lineas | Where-Object { $cuanto.ContainsKey([string]$_.productoId) } | ForEach-Object { @{ presupuestoId = $oferta.id; lineaPresupuestoId = $_.id; cantidad = $cuanto[[string]$_.productoId] } })
    Call POST "/pedidos-venta" @{ clienteId = $clientes[$cliente]; confirmar = $true; omitirCargosDefecto = $true; referencia = $referencia; lineas = $lineasPedir }
}
$cursoAula = Ofrecer 4 7 30 @(@{ productoId = $productos["LIBRO"]; cantidad = 24 }, @{ productoId = $productos["CURSO"]; cantidad = 3 }) @{ referencia = "Aula municipal"; atencionDe = "Biblioteca" }
$null = Call POST "/presupuestos/$($cursoAula.id)/enviado"
$mitad = Pedir 4 $cursoAula @{ [string]$productos["LIBRO"] = 10 } "Aula municipal, 1a entrega"
$oficina = Ofrecer 2 8 30 @(@{ productoId = $papel; cantidad = 40 }, @{ productoId = $productos["LIBRO"]; cantidad = 6 }) @{ referencia = "Oficina tecnica" }
$null = Call POST "/presupuestos/$($oficina.id)/enviado"
$null = Pedir 2 $oficina @{ [string]$papel = 25 } "Oficina tecnica"
$null = Call POST "/presupuestos/$($oficina.id)/cerrar" @{ motivo = "El resto lo compran el ano que viene" }
Paso "2 presupuestos aceptados en parte: del $($cursoAula.numeroCompleto) falta casi todo (pedido $($mitad.numeroCompleto)) y del $($oficina.numeroCompleto) no se espera nada mas"

# Lo que recibe uno y paga otro: dos librerias piden y reciben cada una lo suyo, y todo se factura a la central. Un reparto ya va en una factura de la
# central, con lo de cada tienda; otro albaran espera la siguiente y queda un pedido por entregar.
$central = (Call POST "/clientes" @{ nombre = "Librerias del Bajo Aragon SL"; nifFiscal = "B44182731"; email = "facturas@libreriasbajoaragon.example"; calle = "Calle Mayor 3"; codigoPostal = "44580"; poblacion = "Valderrobres"
    provincia = "Teruel"; formaPagoDefectoId = $formas.transferencia30 }).id
$libreria = @{}
foreach ($t in @(@("Calaceite", "Plaza Mayor 6", "44610"), @("Beceite", "Calle Villanueva 12", "44588"))) {
    $libreria[$t[0]] = (Call POST "/clientes" @{ nombre = "Libreria $($t[0])"; calle = $t[1]; codigoPostal = $t[2]; poblacion = $t[0]; provincia = "Teruel"; facturarAId = $central }).id
}
function Repartir([string]$tiendaLibros, $lineasTienda, [bool]$entrega = $true) {
    $dia = (Get-Date).AddDays(-[Math]::Min(1, (Get-Date).Day - 1)).ToString("yyyy-MM-dd")
    $p = Call POST "/pedidos-venta" @{ clienteId = $libreria[$tiendaLibros]; fecha = $dia; confirmar = $true; lineas = @($lineasTienda) }
    if (-not $entrega) { return $p }
    Call POST "/pedidos-venta/$($p.id)/entregar" @{ fecha = $dia; lineas = @($p.lineas | ForEach-Object { @{ lineaPedidoId = $_.id; cantidad = $_.cantidad } }) }
}
$deCalaceite = Repartir "Calaceite" @(@{ productoId = $productos["LIBRO"]; cantidad = 3 })
$deBeceite = Repartir "Beceite" @(@{ productoId = $productos["LIBRO"]; cantidad = 2 }, @{ productoId = $papel; cantidad = 1 })
$deLaCentral = Call POST "/albaranes-venta/facturar" @{ albaranIds = @($deCalaceite.id, $deBeceite.id) }
$espera = Repartir "Calaceite" @(@{ productoId = $papel; cantidad = 2 })
$null = Repartir "Beceite" @(@{ productoId = $productos["LIBRO"]; cantidad = 1 }) $false
Paso "2 librerias que reciben y su central, que paga: lo de las dos en la factura $($deLaCentral.numeroCompleto), y el albaran $($espera.numeroCompleto) para la siguiente"

# Fuera de la zona euro: una distribuidora de libros de Miami paga en dolares, con su tarifa, y recibe sus documentos en ingles. En el presupuesto se acordo el cambio, que sigue hasta la factura;
# un pedido posterior va al de su dia.
# Lo de fuera lleva su propia numeracion, sin tener que elegirla cada vez.
$null = Call POST "/series" @{ tipoDocumento = "Factura"; prefijo = "EXP"; nombre = "Facturas de exportacion" }
$miami = (Call POST "/clientes" @{ nombre = "Camino Books Inc"; nifIva = "US591234567"; calle = "1200 Brickell Avenue"; codigoPostal = "33131"; poblacion = "Miami"; pais = "US"
    email = "orders@caminobooks.example"; regimenIva = "Exportacion"; divisa = "USD"; idioma = "en"; incoterm = "FCA"; tarifaId = $exportacion; formaPagoDefectoId = $formas.transferencia30 }).id
$null = Call PUT "/series/asignaciones" @{ tipoDocumento = "Factura"; ambito = "Cliente"; terceroId = $miami; prefijo = "EXP" }
$acordado = Call POST "/presupuestos" @{ clienteId = $miami; diasValidez = 30; cambio = 1.08; lineas = @(@{ productoId = $productos["LIBRO"]; cantidad = 12 }, @{ productoId = $papel; cantidad = 2 }) }
$null = Call POST "/presupuestos/$($acordado.id)/enviado"
$embarque = Call POST "/pedidos-venta/desde-presupuesto" @{ presupuestoId = $acordado.id; referencia = "PO-7741"; confirmar = $true }
$embarque = Call GET "/pedidos-venta/$($embarque.id)"
$salida = Call POST "/pedidos-venta/$($embarque.id)/entregar" @{ lineas = @($embarque.lineas | ForEach-Object { @{ lineaPedidoId = $_.id; cantidad = $_.cantidad } }) }
$enDolares = Call POST "/albaranes-venta/facturar" @{ albaranIds = @($salida.id) }
$cobro = (Call POST "/cobros" @{ facturaId = $enDolares.id; importe = 0; importeDivisa = 200; metodo = "Transferencia" }).movimientos[0]
$siguiente = Call POST "/pedidos-venta" @{ clienteId = $miami; confirmar = $true; referencia = "PO-7802"; lineas = @(@{ productoId = $productos["LIBRO"]; cantidad = 6 }) }
Paso "un cliente de Miami que paga en dolares y recibe todo en ingles: la factura $($enDolares.numeroCompleto), de $($enDolares.enDivisa.total) USD al cambio acordado y cobrada en parte (200 USD, con $($cobro.diferenciaCambio) EUR de diferencia de cambio), y el pedido $($siguiente.numeroCompleto) al de su dia"

# 11) Facturas periodicas: las del mes que viene salen solas; el alquiler espera a que alguien la emita, y de las cuotas
#     quedan dos sin facturar.
Write-Host "Facturacion periodica"
function DiaDelMes($meses, $dia) { $n = $mesActual - 1 + $meses; return "{0:D4}-{1:D2}-{2:D2}" -f [int]($anio + [math]::Floor($n / 12)), [int]((($n % 12) + 12) % 12 + 1), [int]$dia }
$marcaAnio = "{a" + [char]0xF1 + "o}"
try {
    Call POST "/facturas-recurrentes" @{
        nombre = "Mantenimiento mensual - Talleres Ebro"
        clienteId = $clientes[2]
        periodicidad = "Mensual"
        primeraEmision = (DiaDelMes 1 1)
        periodo = "Corriente"
        revision = "Porcentaje"; revisionPorcentaje = 2.5; proximaRevision = "$($anio + 1)-07-01"
        enviarPorCorreo = $true
        lineas = @(@{ descripcion = "Mantenimiento de {mes} de $marcaAnio"; cantidad = 1; precioUnitario = 150; codigoIva = "IVA21" })
    } | Out-Null
    # El papel de cada mes va segun tarifa: cada factura lleva el precio que toque ese dia.
    Call POST "/facturas-recurrentes" @{
        nombre = "Papel de cada mes - Talleres Ebro"
        clienteId = $clientes[2]
        periodicidad = "Mensual"
        primeraEmision = (DiaDelMes 1 5)
        lineas = @(@{ productoId = $papel; cantidad = 10; segunTarifa = $true })
    } | Out-Null
    $nave = "Alquiler de la nave peque" + [char]0xF1 + "a"
    Call POST "/facturas-recurrentes" @{
        nombre = $nave
        clienteId = $clientes[0]
        periodicidad = "Trimestral"
        primeraEmision = (DiaDelMes 0 1)
        periodo = "DesdeLaFecha"
        emisionAutomatica = $false
        revision = "Avisar"; proximaRevision = "$($anio + 1)-01-01"
        cabecera = @{ referencia = "Contrato de $marcaAnio"; observaciones = "Renta del {desde} al {hasta}." }
        lineas = @(
            @{ descripcion = "$nave, del {desde} al {hasta}"; cantidad = 3; precioUnitario = 420; codigoIva = "IVA21" },
            @{ descripcion = "Agua y luz"; cantidad = 3; precioUnitario = 35; codigoIva = "IVA21" }
        )
    } | Out-Null
    $cuota = Call POST "/facturas-recurrentes" @{
        nombre = "Etiquetadora a plazos"
        clienteId = $clientes[1]
        periodicidad = "Mensual"
        primeraEmision = (DiaDelMes -2 1)
        maximoFacturas = 12
        emisionAutomatica = $false
        lineas = @(@{ descripcion = "Etiquetadora: cuota {n} de {total}"; cantidad = 1; precioUnitario = 90; codigoIva = "IVA21" })
    }
    Call POST "/facturas-recurrentes/$($cuota.id)/emitir" @{} | Out-Null
    Paso "4 facturas periodicas: una con precio fijo, otra segun tarifa, un alquiler por emitir y unas cuotas con dos meses sin facturar"
} catch {
    Paso "omitida ($($_.Exception.Message))"
}

# 12) Puesto de venta. El precio lo pone la tarifa y se paga con lo que sume: por eso antes se pide cuanto es.
# Se vende en la caja de la tienda, que se abre, se cuenta y se cierra; la de la feria se cierra a ciegas y aun no se ha abierto.
$caja = (Call POST "/cajas" @{ codigo = "01"; nombre = "Tienda"; almacenId = $tienda; fondoHabitual = 100; efectivoMaximo = 400 }).id
$null = Call POST "/series" @{ tipoDocumento = "Ticket"; prefijo = "TF"; nombre = "Tickets de la feria"; seElige = $false }
$null = Call POST "/cajas" @{ codigo = "02"; nombre = "Feria"; serieTickets = "TF"; fondoHabitual = 50; metodos = @("Efectivo", "Tarjeta"); arqueoCiego = $true }
$null = Call POST "/cajas/$caja/abrir" @{ fondo = 100 }
$null = Call POST "/inventario/entrada" @{ productoId = $papel; almacenId = $tienda; cantidad = 24; costeUnitario = 3.1; motivo = "Papel para la tienda" }
function En-Caja($lineasTicket, $metodos, $mas = @{}) {
    $cuerpo = @{ lineas = @($lineasTicket); cajaId = $caja }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    $resto = [decimal](Call POST "/tickets/prever" $cuerpo).total
    $cobrosTicket = @()
    foreach ($m in @($metodos)) {
        $importe = if ($m.importe) { [decimal]$m.importe } else { $resto }
        $resto -= $importe
        $pago = @{ metodo = $m.metodo; importe = $importe }
        if ($m.metodo -eq "Efectivo") { $pago["entregado"] = ([math]::Floor($importe / 5) + 1) * 5 }
        $cobrosTicket += $pago
    }
    $cuerpo["cobros"] = @($cobrosTicket)
    return Call POST "/tickets" $cuerpo
}
$compra = En-Caja @(@{ productoId = $zumo; cantidad = 2 }, @{ productoId = $papel; cantidad = 1 }) @(@{ metodo = "Efectivo" })
# Quien lo compro vuelve a por la factura, y luego devuelve una botella: sale el abono del ticket y otra factura que descuenta lo mismo.
$aNombre = Call POST "/tickets/canje" @{ ticketIds = @($compra.id); clienteId = $clientes[1] }
$vuelta = Call POST "/tickets/devolucion" @{ lineas = @(@{ facturaId = $compra.id; lineaFacturaId = $compra.lineas[0].id; cantidad = 1 })
    motivoId = $causas["NOQUIERE"]; metodo = "Efectivo"; cajaId = $caja; almacenId = $tienda }
$null = En-Caja @(@{ productoId = $productos["LIBRO"]; cantidad = 2 }, @{ descripcion = "Papel de regalo"; cantidad = 2; precioConIva = 1.5; codigoIva = "IVA21" }) @(@{ metodo = "Tarjeta"; importe = 30 }, @{ metodo = "Efectivo" })
$fiado = En-Caja @(@{ productoId = $zumo; cantidad = 3 }) @() @{ clienteId = $clientes[3] }
$enFactura = En-Caja @(@{ productoId = $papel; cantidad = 2 }) @(@{ metodo = "Tarjeta" }) @{ clienteId = $clientes[1]; completa = $true }
$null = Call POST "/cajas/$caja/turno/apuntes" @{ tipo = "Salida"; motivo = "Compra"; importe = 6.4; concepto = "Bolsas" }
# Faltan dos euros al contar. Se deja el fondo de siempre y se vuelve a abrir.
$contado = @((Call GET "/cajas/$caja/turno").formas | ForEach-Object { @{ metodo = $_.metodo; importe = [decimal]$_.esperado - $(if ($_.metodo -eq "Efectivo") { 2 } else { 0 }) } })
$null = Call POST "/cajas/$caja/cerrar" @{ contado = $contado; fondoFinal = 100; nota = "Falta un cambio mal dado" }
$null = Call POST "/cajas/$caja/abrir" @{ fondo = 100 }
$null = En-Caja @(@{ productoId = $zumo; cantidad = 1 }) @(@{ metodo = "Efectivo" })
$unLibro = @(@{ productoId = $productos["LIBRO"]; descripcion = "Libro tecnico"; cantidad = 1 })
$null = Call POST "/tickets/aparcados" @{ nombre = "La del carrito azul"; total = (Call POST "/tickets/prever" @{ lineas = $unLibro }).total; lineas = $unLibro }
Paso "2 cajas: la de la tienda, con un cierre al que le faltan 2 EUR y abierta otra vez, y la de la feria, que se cierra a ciegas"
Paso "5 ventas de mostrador: en efectivo, con tarjeta y efectivo, el $($fiado.numeroCompleto) que el bar deja a deber y la factura $($enFactura.numeroCompleto); y un ticket a medias"
Paso "El ticket $($compra.numeroCompleto) se cambia por la factura $($aNombre.numeroCompleto) y se devuelve una botella: $($vuelta.abonos[0].numero) y $($vuelta.facturas[0].numero)"

# Buzon de facturas: una electronica de la distribuidora, que cita su albaran y no descuenta lo devuelto ni respeta el precio de los libros; la de la luz, en PDF; la de un proveedor
# que todavia no tiene ficha; y una que no era para la empresa, rechazada.
Write-Host "Buzon de facturas"
function Recibir([string]$nombreArchivo, [byte[]]$contenido) { Call POST "/recepcion/facturas" @{ nombreArchivo = $nombreArchivo; contenidoBase64 = [Convert]::ToBase64String($contenido) } }
# Un PDF de una pagina con textos sueltos: x, y (desde arriba), cuerpo y texto.
function Pdf-De($textos) {
    $pintura = (@($textos | ForEach-Object { "BT /F1 $($_[2]) Tf $($_[0]) $(842 - $_[1]) Td ($($_[3].Replace('(', '\(').Replace(')', '\)'))) Tj ET" }) -join "`n")
    $objetos = @("<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>",
        "<</Length $($pintura.Length)>>stream`n$pintura`nendstream", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>")
    $pdf = "%PDF-1.4`n"; $tabla = ""; $n = 0
    foreach ($objeto in $objetos) { $n++; $tabla += "{0:D10} 00000 n `n" -f $pdf.Length; $pdf += "$n 0 obj`n$objeto`nendobj`n" }
    $pdf += "xref`n0 6`n0000000000 65535 f `n${tabla}trailer`n<</Size 6/Root 1 0 R>>`nstartxref`n$($pdf.Length)`n%%EOF`n"
    , [Text.Encoding]::ASCII.GetBytes($pdf)
}
function En-Factura([int]$dias) { (Get-Date).AddDays($dias).ToString("dd/MM/yyyy", [Globalization.CultureInfo]::InvariantCulture) }
$lineasUbl = foreach ($l in @(@("Zumo de naranja 1 l", "", "60", "1.35", "81.00", "10"), @("Libro tecnico", "<StandardItemIdentification><ID>9788412345674</ID></StandardItemIdentification>", "9", "24.80", "223.20", "4"), @("Portes", "", "1", "12.50", "12.50", "21"))) {
    "<InvoiceLine><InvoicedQuantity>$($l[2])</InvoicedQuantity><LineExtensionAmount>$($l[4])</LineExtensionAmount><Item><Name>$($l[0])</Name>$($l[1])<ClassifiedTaxCategory><Percent>$($l[5])</Percent></ClassifiedTaxCategory></Item><Price><PriceAmount>$($l[3])</PriceAmount></Price></InvoiceLine>"
}
$impuestosUbl = foreach ($t in @(@("81.00", "8.10", "10"), @("223.20", "8.93", "4"), @("12.50", "2.63", "21"))) {
    "<TaxSubtotal><TaxableAmount>$($t[0])</TaxableAmount><TaxAmount>$($t[1])</TaxAmount><TaxCategory><Percent>$($t[2])</Percent></TaxCategory></TaxSubtotal>"
}
$ubl = "<Invoice><ID>FA-26/3311</ID><IssueDate>$(Hace 0)</IssueDate><DueDate>$(Hace -30)</DueDate><DocumentCurrencyCode>EUR</DocumentCurrencyCode><DespatchDocumentReference><ID>ALB-21644</ID></DespatchDocumentReference>" +
    "<AccountingSupplierParty><Party><PostalAddress><StreetName>Cami de l'Alter 8</StreetName><CityName>Catarroja</CityName><PostalZone>46470</PostalZone><CountrySubentity>Valencia</CountrySubentity>" +
    "<Country><IdentificationCode>ES</IdentificationCode></Country></PostalAddress><PartyTaxScheme><CompanyID>ESB46444444</CompanyID></PartyTaxScheme>" +
    "<PartyLegalEntity><RegistrationName>Distribuciones Graficas Albufera SL</RegistrationName></PartyLegalEntity></Party></AccountingSupplierParty>" +
    "<AccountingCustomerParty><Party><PartyTaxScheme><CompanyID>ESB44531218</CompanyID></PartyTaxScheme></Party></AccountingCustomerParty><TaxTotal>$(-join $impuestosUbl)</TaxTotal>" +
    "<LegalMonetaryTotal><TaxExclusiveAmount>316.70</TaxExclusiveAmount><TaxInclusiveAmount>336.36</TaxInclusiveAmount><PayableAmount>336.36</PayableAmount></LegalMonetaryTotal>$(-join $lineasUbl)</Invoice>"
$null = Recibir "FA-26-3311.xml" ([Text.Encoding]::ASCII.GetBytes($ubl))
$null = Recibir "Factura luz 0911827.pdf" (Pdf-De @(
    @(50, 60, 16, "Electrica del Turia SA"), @(50, 78, 9, "Avenida de Aragon 30, 46021 Valencia"), @(50, 90, 9, "NIF A46111118"),
    @(340, 60, 11, "FACTURA DE ELECTRICIDAD"), @(340, 78, 9, "Factura numero: 26-0911827"), @(340, 90, 9, "Fecha de factura: $(En-Factura -3)"), @(340, 102, 9, "Fecha de vencimiento: $(En-Factura 12)"),
    @(340, 134, 9, "Estudio Demo Core Evolution SL"), @(340, 146, 9, "NIF B44531218"), @(50, 200, 9, "Concepto"), @(480, 200, 9, "Importe"),
    @(50, 218, 9, "Potencia contratada, 30 dias"), @(480, 218, 9, "48,60 EUR"), @(50, 232, 9, "Energia consumida, 1.214 kWh"), @(480, 232, 9, "182,10 EUR"), @(50, 246, 9, "Alquiler del contador"), @(480, 246, 9, "1,30 EUR"),
    @(320, 290, 9, "Base imponible"), @(480, 290, 9, "232,00 EUR"), @(320, 304, 9, "IVA 21 %"), @(480, 304, 9, "48,72 EUR"), @(320, 322, 11, "Total factura"), @(480, 322, 11, "280,72 EUR"),
    @(50, 380, 9, "Forma de pago: domiciliacion bancaria")))
$null = Recibir "Factura 418 carretillas.pdf" (Pdf-De @(
    @(50, 60, 16, "Carretillas y Elevadores Levante SL"), @(50, 78, 9, "Poligono Fuente del Jarro, calle 7, nave 12"), @(50, 90, 9, "46988 Paterna (Valencia)"), @(50, 102, 9, "CIF: B46551040"),
    @(50, 114, 9, "Tel. 961 340 228 - taller@elevadoreslevante.example"), @(380, 60, 14, "FACTURA"), @(380, 80, 9, "Numero: 2026/418"), @(380, 92, 9, "Fecha: $(En-Factura -1)"),
    @(50, 160, 9, "Cliente: Estudio Demo Core Evolution SL"), @(50, 172, 9, "CIF: B44531218"), @(50, 215, 9, "Descripcion"), @(330, 215, 9, "Cantidad"), @(400, 215, 9, "Precio"), @(480, 215, 9, "Importe"),
    @(50, 232, 9, "Revision anual de la carretilla elevadora"), @(340, 232, 9, "1"), @(400, 232, 9, "145,00"), @(480, 232, 9, "145,00"),
    @(50, 246, 9, "Bateria de traccion 24 V"), @(340, 246, 9, "2"), @(400, 246, 9, "310,50"), @(480, 246, 9, "621,00"),
    @(50, 300, 9, "Base imponible"), @(180, 300, 9, "766,00"), @(50, 314, 9, "IVA 21 %"), @(180, 314, 9, "160,86"), @(50, 332, 11, "TOTAL"), @(180, 332, 11, "926,86 EUR"),
    @(50, 380, 9, "Transferencia a la cuenta ES91 2100 0418 4502 0005 1332")))
$ajena = Recibir "Factura 9120.pdf" (Pdf-De @(
    @(50, 60, 16, "Papeleria Turia SL"), @(50, 78, 9, "NIF A11111119"), @(380, 60, 14, "FACTURA"), @(380, 80, 9, "Numero: 9120-26"), @(380, 92, 9, "Fecha: $(En-Factura -5)"),
    @(50, 140, 9, "Cliente: Hotel Mirador del Cabo SA"), @(50, 152, 9, "NIF A28123453"), @(50, 200, 9, "Rollos de papel termico"), @(480, 200, 9, "36,00"),
    @(50, 250, 9, "Base imponible"), @(180, 250, 9, "36,00"), @(50, 264, 9, "IVA 21 %"), @(180, 264, 9, "7,56"), @(50, 282, 11, "TOTAL"), @(180, 282, 11, "43,56 EUR")))
$null = Call POST "/recepcion/facturas/$($ajena.id)/rechazar" @{ motivo = "Factura de otro cliente" }
Paso "3 facturas por registrar (una electronica con su albaran, una en PDF y la de un proveedor sin ficha) y una rechazada"

# Aprobaciones: al final, para que las reglas no detengan lo anterior. La compradora hace los documentos, el responsable de
# administracion da la primera firma y la de gerencia queda esperando a la cuenta de la demo.
Write-Host "Aprobaciones"
$miembros = @{}
foreach ($m in $Equipo) {
    $codigo = (Call POST "/roles" @{ nombre = $m.Rol; permisos = $m.Permisos }).codigo
    $invitado = Call POST "/usuarios/invitar" @{ email = $m.Correo; nombre = $m.Nombre; rol = $codigo }
    $null = Call POST "/auth/restablecer" @{ token = $invitado.enlaceContrasena; nuevaContrasena = $Pass } -Auth $false
    $miembros[$m.Rol] = $invitado.usuarioId
}
$null = Call PUT "/aprobaciones/reglas" @{ tipoDocumento = "Pedido"; activa = $true; niveles = @(
    @{ desde = 2500; nombre = "Administracion"; aprobadores = @($miembros["Administracion"]) }, @{ desde = 10000; nombre = "Gerencia"; aprobadores = @($login.usuario.id) }) }
$null = Call PUT "/aprobaciones/reglas" @{ tipoDocumento = "SolicitudCompra"; activa = $true; niveles = @(@{ desde = 1000; nombre = "Administracion"; aprobadores = @($miembros["Administracion"]) }) }
$null = Call PUT "/aprobaciones/reglas" @{ tipoDocumento = "Gasto"; activa = $true; niveles = @(@{ desde = 3000; nombre = "Gerencia"; aprobadores = @($login.usuario.id) }) }
$null = Call PUT "/aprobaciones/reglas" @{ tipoDocumento = "Factura"; activa = $true; niveles = @(@{ desde = 25000 }) }
$dueno = $script:token
function Entrar([string]$rol) {
    $correo = ($Equipo | Where-Object { $_.Rol -eq $rol }).Correo
    $script:token = (Call POST "/auth/login" @{ email = $correo; contrasena = $Pass } -Auth $false).token
    $script:token = (Call POST "/empresas/$($emp.id)/seleccionar").token
}
Entrar "Compras"
$campana = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $proveedores.distribuidora; referencia = "Campana escolar"; lineas = @(@{ productoId = $productos["LIBRO"]; descripcion = "Libro tecnico"; cantidad = 800; precioUnitario = 14 }) }
$null = Call POST "/compras/pedidos" @{ confirmar = $true; proveedorId = $proveedores.papeleria; lineas = @(@{ productoId = $papel; descripcion = "Papel A4 80 g"; cantidad = 900; precioUnitario = 3.4 }) }
$null = Call POST "/compras/facturas" @{ proveedorTexto = "Talleres Huerta Sur SL"; proveedorNif = "B46204178"; numeroFacturaProveedor = "T-0402"; concepto = "Reparacion de la camara frigorifica"
    lineas = @(@{ descripcion = "Sustitucion del compresor"; cantidad = 1; precioUnitario = 3150; codigoIva = "IVA21" }) }
Entrar "Administracion"
$pendiente = @(Call GET "/aprobaciones/solicitudes?porFirmar=true") | ForEach-Object { $_ } | Where-Object { $_.documentoId -eq $campana.id }
$null = Call POST "/aprobaciones/solicitudes/$($pendiente.id)/aprobar" @{ comentario = "Dentro del presupuesto de la campana." }

# Solicitudes de compra: el almacen solicita y compras aprueba y pide. La de mas de 1.000 EUR espera la firma de administracion.
function Solicitar($lineas, [bool]$enviar = $true, $mas = @{}) {
    $cuerpo = @{ lineas = @($lineas); enviar = $enviar }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    return Call POST "/compras/solicitudes" $cuerpo
}
Entrar "Almacen"
$consumibles = Solicitar @(@{ productoId = $papel; descripcion = "Papel A4 80 g"; cantidad = 6; unidad = "caja" }, @{ productoId = $film; descripcion = "Film estirable 500 mm"; cantidad = 24 },
    @{ descripcion = "Etiquetas termicas 100 x 150"; cantidad = 10; unidad = "rollo"; precioEstimado = 7.8; proveedorTexto = "Etiquetas Levante SL" }) $true @{
    fechaNecesaria = (Get-Date).AddDays(10).ToString("yyyy-MM-dd"); centroCosteId = $centros["ADM"]; justificacion = "Consumibles de expedicion" }
$guantes = Solicitar @(@{ descripcion = "Guantes de proteccion, talla 9"; cantidad = 40; unidad = "par"; precioEstimado = 2.35; proveedorTexto = "Proteccion Laboral Turia SL" },
    @{ descripcion = "Chaleco reflectante"; cantidad = 8; precioEstimado = 6.9; proveedorTexto = "Proteccion Laboral Turia SL" }) $true @{
    urgente = $true; fechaNecesaria = (Get-Date).AddDays(4).ToString("yyyy-MM-dd"); justificacion = "Reposicion de los equipos de proteccion individual" }
$transpaleta = Solicitar @(@{ descripcion = "Transpaleta electrica de 1.500 kg"; cantidad = 1; precioEstimado = 1850; proveedorTexto = "Elevacion Huerta SL" }) $true @{
    fechaNecesaria = (Get-Date).AddDays(30).ToString("yyyy-MM-dd"); justificacion = "Sustitucion de la transpaleta averiada"; notas = "Presupuesto de reparacion: 1.120 EUR." }
$sillas = Solicitar @(@{ descripcion = "Silla de oficina"; cantidad = 2; precioEstimado = 180 }) $true @{ centroCosteId = $centros["ADM"] }
$null = Solicitar @(@{ descripcion = "Bascula de suelo de 600 kg"; cantidad = 1 }) $false @{ justificacion = "Control de peso en la recepcion" }
Entrar "Compras"
foreach ($s in @($consumibles, $guantes)) { $null = Call POST "/compras/solicitudes/$($s.id)/aprobar" @{} }
$null = Call POST "/compras/solicitudes/$($sillas.id)/rechazar" @{ motivo = "Hay dos sillas disponibles en la sala de juntas" }
$pedidoSolicitado = @(Call POST "/compras/solicitudes/pedidos" @{ confirmar = $true; lineas = @(@{ lineaId = $consumibles.lineas[0].id }) }) | ForEach-Object { $_ } | Select-Object -First 1

# Peticiones de oferta: una con tres ofertas por comparar, en euros y en dolares; otra con lo solicitado, a la espera; y otra adjudicada a dos proveedores.
function PedirOferta([string]$asunto, $lineas, $invitados, [int]$dias, $mas = @{}) {
    $cuerpo = @{ asunto = $asunto; lineas = @($lineas); proveedores = @($invitados); fecha = (Get-Date).AddDays(-$dias).ToString("yyyy-MM-dd") }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    $peticion = Call POST "/compras/peticiones-oferta" $cuerpo
    return Call POST "/compras/peticiones-oferta/$($peticion.id)/marcar-enviada" @{ via = "Email" }
}
function Ofertar($peticion, [int]$n, $precios, [int]$vale, [int]$dias, $mas = @{}) {
    $suyos = @()
    for ($i = 0; $i -lt $precios.Count; $i++) { if ($precios[$i]) { $x = $precios[$i].Clone(); $x["lineaId"] = $peticion.lineas[$i].id; $suyos += $x } }
    $cuerpo = @{ fecha = (Get-Date).AddDays(-$dias).ToString("yyyy-MM-dd"); validaHasta = (Get-Date).AddDays($vale).ToString("yyyy-MM-dd"); precios = @($suyos) }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    $null = Call PUT "/compras/peticiones-oferta/$($peticion.id)/proveedores/$($peticion.ofertas[$n].id)/oferta" $cuerpo
}
$envases = PedirOferta "Envases y embalaje, primer semestre" @(@{ productoId = $film; cantidad = 1200; especificaciones = "Manual, 23 micras, mandril de 50 mm" }, @{ productoId = $bandeja; cantidad = 40000 },
    @{ descripcion = "Caja de carton 400 x 300 x 200"; cantidad = 2500; precioReferencia = 0.64; especificaciones = "Canal doble, sin impresion" }) @(
    @{ proveedorId = $proveedores.papeleria }, @{ proveedorId = $proveedores.distribuidora }, @{ proveedorId = $boston }, @{ nombre = "Envases del Jucar SL"; email = "comercial@envasesjucar.example" }) 8 @{
    fechaLimite = (Get-Date).AddDays(3).ToString("yyyy-MM-dd"); fechaNecesaria = (Get-Date).AddDays(25).ToString("yyyy-MM-dd"); observaciones = "Entregas parciales a convenir." }
Ofertar $envases 0 @(@{ precio = 6.2; descuento = 5 }, @{ precio = 0.048 }, @{ precio = 0.66 }) 30 4 @{ referencia = "PT-1187"; plazoDias = 3 }
Ofertar $envases 1 @(@{ precio = 5.95 }, $null, @{ precio = 0.59; cantidadMinima = 2000 }) 15 3 @{ referencia = "OF-26/0342"; plazoDias = 5; portes = 45 }
Ofertar $envases 2 @(@{ precio = 5.4; cantidadMinima = 1000 }, @{ precio = 0.049 }, $null) 45 2 @{ referencia = "Q-3512"; divisa = "USD"; plazoDias = 35; incoterm = "FOB"; portes = 480 }
$null = Call POST "/compras/peticiones-oferta/$($envases.id)/proveedores/$($envases.ofertas[3].id)/declinar" @{ motivo = "Sin capacidad de fabricacion hasta marzo" }
$proteccion = PedirOferta "Equipos de proteccion individual" @($guantes.lineas | ForEach-Object { @{ lineaSolicitudId = $_.id; cantidad = $_.cantidad } }) @(
    @{ nombre = "Proteccion Laboral Turia SL"; email = "ventas@proteccionturia.example" }, @{ nombre = "Suministros Industriales Albal SL"; email = "ofertas@suministrosalbal.example" }) 0 @{
    fechaLimite = (Get-Date).AddDays(2).ToString("yyyy-MM-dd") }
$oficina = PedirOferta "Material de oficina" @(@{ productoId = $papel; descripcion = "Papel A4 80 g"; cantidad = 40 }, @{ descripcion = "Archivador A4, lomo ancho"; cantidad = 150; precioReferencia = 2.1 }) @(
    @{ proveedorId = $proveedores.papeleria }, @{ proveedorId = $proveedores.distribuidora }) 12
Ofertar $oficina 0 @(@{ precio = 14.2 }, @{ precio = 2.05 }) 20 9 @{ referencia = "PT-1164"; plazoDias = 2 }
Ofertar $oficina 1 @(@{ precio = 14.75 }, @{ precio = 1.78 }) 20 8 @{ referencia = "OF-26/0317"; plazoDias = 1 }
$adjudicados = @(Call POST "/compras/peticiones-oferta/$($oficina.id)/adjudicar" @{ confirmar = $true; guardarPrecios = $true; lineas = @(
    @{ lineaId = $oficina.lineas[0].id; ofertaId = $oficina.ofertas[0].id }, @{ lineaId = $oficina.lineas[1].id; ofertaId = $oficina.ofertas[1].id }) }) | ForEach-Object { $_ }
$script:token = $dueno
Paso "4 reglas: pedidos de compra desde 2.500 EUR (dos firmas desde 10.000 EUR), solicitudes de compra desde 1.000 EUR, facturas de compra desde 3.000 EUR y facturas de venta desde 25.000 EUR"
Paso "4 documentos por aprobar; el $($campana.numeroCompleto), ya con la firma de administracion"
Paso "5 solicitudes de compra: la $($consumibles.numero) pedida en parte con el $($pedidoSolicitado.numero), la $($guantes.numero) por pedir, la $($transpaleta.numero) pendiente de firma, una rechazada y otra en borrador"
Paso "3 peticiones de oferta: la $($envases.numero) con tres ofertas por comparar, la $($proteccion.numero) a la espera de respuesta y la $($oficina.numero) adjudicada con el $(($adjudicados | ForEach-Object { $_.numero }) -join ' y el ')"

# Remesas de adeudos: una cobrada con las comisiones que factura el banco y un adeudo devuelto con sus gastos, otra al descuento ya anticipada y otra por presentar.
Write-Host "Remesas de adeudos"
$cuentasPropias = @{}
foreach ($c in (Call GET "/tesoreria/cuentas-bancarias")) { $cuentasPropias[$c.iban -replace " ", ""] = $c.id }
$operativa = $cuentasPropias["ES2000810200280001234567"]
$entidad = Call POST "/proveedores" @{ nombre = "Banco de Sabadell SA"; nifFiscal = "A08000143"; esAcreedor = $true; tipoAcreedor = "Financiera"; poblacion = "Alicante"; provincia = "Alicante" }
$null = Call PUT "/tesoreria/cuentas-bancarias/$operativa" @{ acreedorId = $entidad.id }
$domiciliados = @()
foreach ($d in @(@(0, "recibo30", 45, 840), @(0, "recibo30", 44, 1260), @(2, "recibo30", 43, 2150), @(0, "recibo30", 12, 975), @(2, "recibo306090", 10, 3600), @(0, "recibo30", 3, 615))) {
    $texto = if ($d[0]) { "Mantenimiento de equipos" } else { "Soporte de aplicaciones" }
    $f = Call POST "/facturas" @{ clienteId = $clientes[$d[0]]; formaPagoId = $formas[$d[1]]; fechaEmision = (Hace $d[2])
        lineas = @(@{ descripcion = $texto; cantidad = 1; precioUnitario = $d[3]; codigoIva = "IVA21" }) }
    $domiciliados += $f.id
}
function Remesar($facturas, $esquema, $modalidad = "Cobro", $cargo = $null, [int]$plazos = 1) {
    $suyos = @(foreach ($f in $facturas) { foreach ($n in 1..$plazos) { @{ tipo = "Factura"; documentoId = $f; numero = $n } } })
    return Call POST "/tesoreria/remesa" @{ vencimientos = $suyos; esquema = $esquema; modalidad = $modalidad; cuentaBancariaId = $operativa; fechaCobro = $cargo }
}
$cobrada = Remesar @($domiciliados[0], $domiciliados[1]) "Core" "Cobro" (Hace 8)
$null = Call POST "/tesoreria/remesas/$($cobrada.remesaId)/presentar" @{ fecha = (Hace 12) }
$propuesta = Call GET "/tesoreria/remesas/$($cobrada.remesaId)/propuesta?tipo=Cobro&fecha=$(Hace 0)"
$detalle = Call POST "/tesoreria/remesas/$($cobrada.remesaId)/cobrar" @{ hasta = (Hace 0); gastos = @{ comisiones = $propuesta.comisiones; iva = $propuesta.iva; numeroFactura = "LIQ-2026/11873" } }
$null = Call POST "/tesoreria/remesas/devoluciones" @{ adeudos = @(@{ lineaId = @($detalle.lineas)[0].id; codigo = "AM04"; gastos = 7.26 }); fecha = (Hace 4); iva = 1.26; numeroFactura = "DEV-2026/00412"; repercutir = $true }
$anticipada = Remesar @($domiciliados[4]) "B2B" "Descuento" $null 3
$propuesta = Call GET "/tesoreria/remesas/$($anticipada.remesaId)/propuesta?tipo=Anticipo&fecha=$(Hace 5)"
$null = Call POST "/tesoreria/remesas/$($anticipada.remesaId)/presentar" @{ fecha = (Hace 6) }
$null = Call POST "/tesoreria/remesas/$($anticipada.remesaId)/anticipar" @{ fecha = (Hace 5); intereses = $propuesta.intereses; comisiones = $propuesta.comisiones }
$preparada = Remesar @($domiciliados[3]) "Core"
Paso "remesa $($cobrada.numero) cobrada, con un adeudo devuelto y sus gastos reclamados; remesa $($anticipada.numero) al descuento, anticipada; y remesa $($preparada.numero) por presentar"

# Remesas de pagos: una de transferencias pagada, con la que rechazo el banco, y otra de confirming que hizo administracion y espera la firma de gerencia.
Write-Host "Remesas de pagos"
$cuentaPagos = $cuentasPropias["ES9121000418450200051332"]
$null = Call PUT "/aprobaciones/reglas" @{ tipoDocumento = "RemesaPago"; activa = $true; niveles = @(@{ desde = 4000; nombre = "Gerencia"; aprobadores = @($login.usuario.id) }) }
function PorPagar($quien, $numero, $concepto, [int]$dias, $base, $iva = "IVA21") {
    $cuenta = if ($numero -like "DG-*") { "627" } else { "602" }
    $f = Call POST "/compras/facturas" @{ proveedorId = $proveedores[$quien]; numeroFacturaProveedor = $numero; concepto = $concepto; fechaFactura = (Hace $dias); fecha = (Hace $dias)
        lineas = @(@{ descripcion = $concepto; cantidad = 1; precioUnitario = $base; codigoIva = $iva; cuenta = $cuenta }) }
    return @{ tipo = "Gasto"; documentoId = $f.id; numero = 1 }
}
$transferidas = (Call POST "/tesoreria/remesas-pago" @{ formato = "Transferencia"; fecha = (Hace 0); cuentaBancariaId = $cuentaPagos; agrupar = $true; notas = "Pagos de la semana"; vencimientos = @(
    (PorPagar "papeleria" "2301-26" "Archivadores y carpetas" 36 284.5), (PorPagar "papeleria" "2318-26" "Consumibles de impresion" 34 412), (PorPagar "distribuidora" "DG-0911" "Impresion de catalogos" 35 890)) }).remesa
$rutaPago = "/tesoreria/remesas-pago/$($transferidas.id)"
$null = Call POST "$rutaPago/presentar" @{ fecha = (Hace 0) }
$propuesta = Call GET "$rutaPago/propuesta"
$pagada = Call POST "$rutaPago/pagar" @{ hasta = (Hace 0); gastos = @{ comisiones = $propuesta.comisiones; iva = 0 } }
$devuelta = @($pagada.lineas | Where-Object { $_.referencia -eq "DG-0911" })[0]
$null = Call POST "/tesoreria/remesas-pago/rechazos" @{ pagos = @(@{ lineaId = $devuelta.id; codigo = "AC04"; gastos = 0 }); fecha = (Hace 0) }
$recambios = @((PorPagar "muller" "RE-26-4471" "Recambios de la linea de envasado" 9 2480 $null), (PorPagar "muller" "RE-26-4502" "Rodamientos y correas" 5 1985 $null))
Entrar "Administracion"
$porFirmar = (Call POST "/tesoreria/remesas-pago" @{ formato = "Confirming"; cuentaBancariaId = $operativa; agrupar = $false; vencimientos = $recambios }).remesa
$script:token = $dueno
Paso "remesa $($transferidas.numero) pagada, con una transferencia rechazada por el banco, y remesa $($porFirmar.numero) de confirming, pendiente de la firma de gerencia"

# Tesoreria: un cobro y un pago de varios vencimientos a la vez, un traspaso entre cuentas, unos intereses y un cobro anulado.
Write-Host "Tesoreria"
$poliza = $cuentasPropias["ES1720852066623456789011"]
function Saldar($sentido, $cuenta, [int]$dias, [int]$cuantos, $mas = @{}) {
    # Los del tercero que mas tiene pendientes en euros y sin remesa.
    $dia = (Get-Date).AddDays(-$dias).ToString("yyyy-MM-dd")
    $suyos = (Call GET "/tesoreria/cartera?sentido=$sentido").lineas |
        Where-Object { $_.divisa -eq "EUR" -and -not $_.remesa -and $_.pendiente -gt 0 -and $_.terceroId -and "$($_.emision)".Substring(0, 10) -le $dia } |
        Group-Object terceroId | Sort-Object Count -Descending | Select-Object -First 1
    if (-not $suyos) { return $null }
    $cuerpo = @{ tipo = $sentido; fecha = $dia; cuentaBancariaId = $cuenta; medio = "Transferencia"
        partidas = @($suyos.Group | Select-Object -First $cuantos | ForEach-Object { @{ tipo = $_.tipo; documentoId = $_.documentoId; vencimiento = $_.vencimiento; importe = $_.pendiente } }) }
    foreach ($k in $mas.Keys) { $cuerpo[$k] = $mas[$k] }
    return Call POST "/tesoreria/operaciones" $cuerpo
}
$cobrado = Saldar "Cobro" $operativa 1 2 @{ referencia = "TRF 0088412"; conceptos = @(@{ concepto = "ComisionBancaria"; importe = 1.2 }) }
$pagado = Saldar "Pago" $cuentaPagos 1 2 @{ referencia = "Pago semanal"; conceptos = @(@{ concepto = "ComisionBancaria"; importe = 0.6 }) }
$porError = Saldar "Cobro" $operativa 0 1 @{ referencia = "TRF 0088530" }
if ($porError) { $null = Call POST "/tesoreria/operaciones/$($porError.id)/anular" @{ motivo = "El ingreso era de otro cliente" } }
$traspaso = Call POST "/tesoreria/operaciones" @{ tipo = "Traspaso"; fecha = (Get-Date).AddDays(-3).ToString("yyyy-MM-dd"); cuentaBancariaId = $operativa; destinoCuentaId = $cuentaPagos; importe = 6000
    medio = "Transferencia"; notas = "Provision para los pagos de fin de mes"; conceptos = @(@{ concepto = "ComisionBancaria"; importe = 0.45 }) }
$null = Call POST "/tesoreria/operaciones" @{ tipo = "Apunte"; fecha = (Get-Date).AddDays(-2).ToString("yyyy-MM-dd"); cuentaBancariaId = $poliza; referencia = "Liquidacion trimestral"
    conceptos = @(@{ concepto = "InteresesDeudores"; importe = 86.4 }, @{ concepto = "ComisionBancaria"; importe = 37.5; descripcion = "Comision de no dispuesto" }) }
Paso "cobro $($cobrado.numero) de $(@($cobrado.partidas).Count) vencimientos, pago $($pagado.numero) de $(@($pagado.partidas).Count), traspaso $($traspaso.numero), intereses de la poliza y un cobro anulado"

# Pagares y cheques: recibidos en cartera, uno vencido, uno renovado con intereses, un cheque ingresado y un pagare devuelto con sus gastos; y dos emitidos a un proveedor, uno entregado.
Write-Host "Pagares y cheques"
function Dentro([int]$dias) { return (Get-Date).AddDays($dias).ToString("yyyy-MM-dd") }
function Vendida([int]$cual, [int]$dias, $base) {
    $f = Call POST "/facturas" @{ clienteId = $clientes[$cual]; formaPagoId = $formas["transferencia30"]; fechaEmision = (Hace $dias)
        lineas = @(@{ descripcion = "Suministro de equipos"; cantidad = 1; precioUnitario = $base; codigoIva = "IVA21" }) }
    return @{ tipo = "Factura"; documentoId = $f.id; numero = 1 }
}
function Documentar($sentido, $vencimientos, $fecha, $cuenta, $documentos) {
    return @(Call POST "/tesoreria/efectos" @{ sentido = $sentido; vencimientos = @($vencimientos); fecha = $fecha; cuentaBancariaId = $cuenta; efectos = @($documentos) })
}
$null = Documentar "Cobro" @((Vendida 1 6 1840), (Vendida 1 5 920)) (Hace 2) $operativa @(@{ clase = "Pagare"; numero = "8200123"; vencimiento = (Dentro 43); entidad = "Cajamar" })
$null = Documentar "Cobro" @((Vendida 1 55 640)) (Hace 50) $operativa @(@{ clase = "Pagare"; numero = "8200098"; vencimiento = (Hace 3); entidad = "Cajamar" })
$aplazado = (Documentar "Cobro" @((Vendida 3 40 1500)) (Hace 35) $operativa @(@{ clase = "Pagare"; numero = "7711040"; vencimiento = (Dentro 2); entidad = "Ibercaja" }))[0]
$null = Call POST "/tesoreria/efectos/renovar" @{ efectos = @($aplazado.id); intereses = 25; nuevos = @(
    @{ clase = "Pagare"; numero = "7711058"; vencimiento = (Dentro 32); importe = 900 }, @{ clase = "Pagare"; numero = "7711059"; vencimiento = (Dentro 62); importe = [math]::Round($aplazado.importe + 25 - 900, 2) }) }
$cheque = (Documentar "Cobro" @((Vendida 3 20 310)) (Hace 6) $operativa @(@{ clase = "Cheque"; numero = "3300417"; vencimiento = (Hace 6); entidad = "Ibercaja"; cruzado = $true }))[0]
$null = Call POST "/tesoreria/efectos/liquidar" @{ efectos = @($cheque.id); fecha = (Hace 5) }
$impagado = (Documentar "Cobro" @((Vendida 2 48 780)) (Hace 45) $operativa @(@{ clase = "Pagare"; numero = "5500231"; vencimiento = (Hace 9); entidad = "Banco Santander" }))[0]
$null = Call POST "/tesoreria/efectos/liquidar" @{ efectos = @($impagado.id); gastos = @{ comisiones = 4.5; iva = 0 } }
$null = Call POST "/tesoreria/efectos/devolver" @{ efectos = @(@{ id = $impagado.id; motivo = "Falta de fondos"; gastos = 38.6 }); fecha = (Hace 6); repercutir = $true }
$emitidos = Documentar "Pago" @((PorPagar "distribuidora" "DG-0958" "Carteleria y rotulacion" 12 1950)) (Hace 4) $cuentaPagos @(
    @{ clase = "Pagare"; numero = "4400017"; vencimiento = (Dentro 26); importe = 1180 }, @{ clase = "Pagare"; numero = "4400018"; vencimiento = (Dentro 56); importe = 1179.5 })
$null = Call POST "/tesoreria/efectos/$($emitidos[0].id)/entregar" @{ fecha = (Hace 3) }
Paso "6 recibidos: 4 en cartera, dos de ellos de una renovacion, un cheque ingresado y un pagare devuelto; y 2 pagares emitidos"

Write-Host "`nListo! Datos de demo cargados."
Credenciales

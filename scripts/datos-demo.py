#!/usr/bin/env python3
"""
Datos de demostración para Core Evolution.

Rellena una instancia recién arrancada con una empresa, clientes, artículos,
facturas repartidas por el año, cobros (algunos parciales), gastos y una factura
recurrente, para que el panel y los informes tengan contenido nada más entrar.

Uso:
    python3 scripts/datos-demo.py                       # contra http://localhost:3400
    python3 scripts/datos-demo.py http://localhost:8080 # otra URL base

Solo usa la biblioteca estándar (urllib): no requiere instalar nada.
Pensado para una base de datos de desarrollo/demo, no para producción.
"""
import base64
import json
import sys
import urllib.request
import urllib.error
from datetime import date, datetime, timedelta
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError

BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:3400").rstrip("/")

# Credenciales de la cuenta de demo (te servirán para entrar en la interfaz).
EMAIL = "demo@coreevolution.es"
NOMBRE = "Dueño Demo"
PASS = "Demo1234!"
# El resto del equipo: quien solicita, quien compra y quien aprueba lo que se compra.
EQUIPO = {
    "almacen": ("almacen@coreevolution.es", "Laura Gil", "Almacén", ["compra.solicitar", "producto.leer", "inventario.gestionar"]),
    "compras": ("compras@coreevolution.es", "Marta Ruiz", "Compras", ["compra.gestionar", "gasto.gestionar", "producto.leer", "inventario.gestionar", "contabilidad.leer"]),
    "administracion": ("administracion@coreevolution.es", "Luis Prieto", "Administración", ["aprobacion.aprobar", "compra.leer", "gasto.gestionar", "factura.leer", "cliente.leer", "producto.leer",
                       "contabilidad.gestionar", "cobro.registrar", "pago.registrar", "informe.leer", "recepcion.leer", "recepcion.gestionar", "recepcion.contabilizar"]),
}

# El día es el de España, como en el servidor: pasada la medianoche no es el mismo que el de una máquina en UTC.
try:
    HOY = datetime.now(ZoneInfo("Europe/Madrid")).date()
except ZoneInfoNotFoundError:  # Windows sin la base de zonas horarias: el suyo
    HOY = date.today()

_token = None


def llamar(metodo, ruta, cuerpo=None, auth=True):
    datos = json.dumps(cuerpo).encode() if cuerpo is not None else None
    req = urllib.request.Request(BASE + ruta, data=datos, method=metodo)
    req.add_header("Content-Type", "application/json")
    if auth and _token:
        req.add_header("Authorization", "Bearer " + _token)
    try:
        with urllib.request.urlopen(req) as r:
            texto = r.read().decode()
            return json.loads(texto) if texto else {}
    except urllib.error.HTTPError as e:
        detalle = e.read().decode()
        raise RuntimeError(f"{metodo} {ruta} -> {e.code}: {detalle}") from None


def paso(msg):
    print("  " + msg)


def en_base64(contenido):
    return base64.b64encode(contenido).decode()


def pdf_de(textos):
    """Un PDF de una página con textos sueltos: (x, y, cuerpo, texto), con la y desde arriba."""
    escapar = lambda t: t.replace("\\", "\\\\").replace("(", "\\(").replace(")", "\\)")
    pintura = "\n".join(f"BT /F1 {cuerpo} Tf {x} {842 - y} Td ({escapar(texto)}) Tj ET" for x, y, cuerpo, texto in textos).encode("cp1252")
    objetos = [b"<</Type/Catalog/Pages 2 0 R>>", b"<</Type/Pages/Kids[3 0 R]/Count 1>>",
               b"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>",
               b"<</Length " + str(len(pintura)).encode() + b">>stream\n" + pintura + b"\nendstream",
               b"<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>"]
    pdf, donde = b"%PDF-1.4\n", []
    for n, objeto in enumerate(objetos, 1):
        donde.append(len(pdf))
        pdf += str(n).encode() + b" 0 obj\n" + objeto + b"\nendobj\n"
    tabla = b"".join(b"%010d 00000 n \n" % d for d in donde)
    return pdf + b"xref\n0 6\n0000000000 65535 f \n" + tabla + b"trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n" + str(len(pdf)).encode() + b"\n%%EOF\n"


def main():
    global _token
    print(f"Core Evolution · sembrando datos de demo en {BASE}\n")

    # Comprobación de vida.
    try:
        llamar("GET", "/salud", auth=False)
    except Exception as e:
        print(f"No se llega a la API en {BASE}. ¿Está arrancada? ({e})")
        sys.exit(1)

    # 1) Cuenta: registrar (o reutilizar si ya existe) e iniciar sesión.
    print("Cuenta")
    try:
        llamar("POST", "/auth/registro", {"email": EMAIL, "nombre": NOMBRE, "contrasena": PASS}, auth=False)
        paso("usuario de demo creado")
    except RuntimeError:
        paso("el usuario de demo ya existía, reutilizándolo")
    login = llamar("POST", "/auth/login", {"email": EMAIL, "contrasena": PASS}, auth=False)
    _token = login["token"]
    paso("sesión iniciada")

    # 2) Empresa: crear si no hay ninguna, y seleccionarla.
    print("Empresa")
    empresas = llamar("GET", "/empresas")
    creada = not empresas
    if empresas:
        emp = empresas[0]
        paso(f"reutilizando «{emp.get('razonSocial', emp['id'])}»")
    else:
        llamar("POST", "/empresas", {
            "nif": "B44531218", "razonSocial": "Estudio Demo Core Evolution SL",
            "calle": "Calle Mayor 1", "codigoPostal": "44600",
            "poblacion": "Alcañiz", "provincia": "Teruel",
        })
        emp = llamar("GET", "/empresas")[0]
        paso(f"creada «{emp['razonSocial']}»")
    _token = llamar("POST", f"/empresas/{emp['id']}/seleccionar")["token"]
    if creada:
        # Datos de cobro: cuenta de la empresa e identificador de acreedor SEPA (ES + control + sufijo 000 + NIF).
        llamar("PUT", "/empresas/actual/cobro", {"iban": "ES20 0081 0200 2800 0123 4567", "identificadorAcreedor": "ES34000B44531218"})
        paso("datos de cobro SEPA (identificador de acreedor ES34000B44531218)")

        # Las cuentas de la empresa: dos corrientes, con lo pactado con cada entidad, y una póliza de crédito.
        principio = f"{HOY.year - 1}-01-01"
        llamar("POST", "/tesoreria/cuentas-bancarias", {
            "alias": "Sabadell operativa", "iban": "ES20 0081 0200 2800 0123 4567", "saldoInicial": 42000, "fechaSaldoInicial": principio,
            "oficina": "0200 Alcañiz", "gestor": "Pilar Monreal", "telefono": "978 830 100", "email": "empresas.alcaniz@sabadell.example",
            "condiciones": {"gastoRemesa": 6, "gestionPorcentaje": 0.2, "gestionMinimo": 0.6, "descuentoLimite": 60000, "descuentoInteres": 5.25,
                            "descuentoDiasMinimos": 15, "descuentoPorcentaje": 0.3, "descuentoMinimo": 3, "devolucionPorcentaje": 3, "devolucionMinimo": 6,
                            "transferencia": 0.45, "ivaComisiones": 21}})
        llamar("POST", "/tesoreria/cuentas-bancarias", {
            "alias": "CaixaBank pagos", "iban": "ES91 2100 0418 4502 0005 1332", "saldoInicial": 15000, "fechaSaldoInicial": principio, "sufijoOrdenante": "001", "contratoConfirming": "CF-2026-0417",
            "condiciones": {"transferencia": 0.3}})
        llamar("POST", "/tesoreria/cuentas-bancarias", {
            "alias": "Póliza Ibercaja", "iban": "ES17 2085 2066 6234 5678 9011", "tipo": "Credito", "fechaSaldoInicial": principio,
            "condiciones": {"creditoLimite": 30000, "creditoVencimiento": f"{HOY.year + 1}-06-30", "creditoInteres": 4.9, "creditoNoDispuesto": 0.5}})
        paso("3 cuentas bancarias: dos corrientes y una póliza de crédito")

    # Plan «Empresa»: habilita todas las pantallas (personal, proyectos, producción, API…)
    # para que la demo se pueda probar completa, no solo el núcleo de la Pyme.
    try:
        llamar("PUT", "/empresas/actual/plan", {"plan": "Empresa"})
        paso("plan «Empresa» activado (todas las pantallas visibles)")
    except RuntimeError:
        paso("no se pudo ajustar el plan (se continúa con el actual)")

    # Si ya hay facturas, no volvemos a sembrar (evita duplicados al reejecutar).
    if llamar("GET", "/facturas"):
        print("\nLa empresa ya tiene facturas: no se vuelve a sembrar para no duplicar.")
        credenciales()
        return

    # 3) Formas de pago: el medio decide qué va en una remesa de recibos, qué se paga por transferencia o
    #    confirming y con qué método sale un cobro al contado en el cierre de caja.
    print("Formas de pago")
    formas = {}
    for clave, datos in [
        ("efectivo", {"nombre": "Contado en efectivo", "medio": "Efectivo", "generaVencimiento": False, "diasVencimiento": 0, "registrarPagoAutomatico": True}),
        ("transferencia30", {"nombre": "Transferencia a 30 días", "medio": "Transferencia", "generaVencimiento": True, "diasVencimiento": 30, "registrarPagoAutomatico": False,
                             "nombreEnIdiomas": {"en": "Bank transfer, 30 days", "fr": "Virement à 30 jours"}}),
        ("recibo30", {"nombre": "Recibo domiciliado a 30 días", "medio": "Domiciliacion", "generaVencimiento": True, "diasVencimiento": 30, "registrarPagoAutomatico": False}),
        ("recibo306090", {"nombre": "Recibo 30/60/90", "medio": "Domiciliacion", "uso": "Cobros", "generaVencimiento": True, "diasVencimiento": 30,
                          "numeroPlazos": 3, "diasEntrePlazos": 30, "registrarPagoAutomatico": False}),
        ("anticipo", {"nombre": "30 % al pedido y 70 % a 60 días", "medio": "Transferencia", "uso": "Cobros", "generaVencimiento": True, "diasVencimiento": 0,
                      "tramos": [{"dias": 0, "porcentaje": 30}, {"dias": 60, "porcentaje": 70}], "registrarPagoAutomatico": False}),
        ("tarjeta", {"nombre": "Tarjeta (TPV)", "medio": "Tarjeta", "uso": "Cobros", "generaVencimiento": False, "diasVencimiento": 0, "registrarPagoAutomatico": True}),
        ("confirming90", {"nombre": "Confirming a 90 días", "medio": "Confirming", "uso": "Pagos", "generaVencimiento": True, "diasVencimiento": 90, "registrarPagoAutomatico": False}),
        ("pagare60", {"nombre": "Pagaré a 60 días fin de mes", "medio": "Pagare", "uso": "Pagos", "generaVencimiento": True, "diasVencimiento": 60,
                      "finDeMes": True, "registrarPagoAutomatico": False}),
    ]:
        formas[clave] = llamar("POST", "/formas-pago", datos)["id"]
    paso(f"{len(formas)} formas de pago (efectivo y tarjeta al contado, transferencia, recibos 30 y 30/60/90, "
         "anticipo 30 % + 70 %, confirming y pagaré a fin de mes)")

    # 4) Familias de artículos y comerciales. Las comisiones particulares de un comercial van por familia
    #    (una regla de la familia vale para sus subfamilias) o por cliente; cada línea de factura guarda el %
    #    que le tocó al emitirla, así que cambiar una regla no altera lo ya facturado.
    print("Códigos de mercancía, familias y comerciales")
    #    Con ellos se declaran los artículos en Intrastat y en la aduana. Las camisetas, además de por kilos, por unidades.
    mercancias = [
        ("49019900", "Libros, folletos e impresos similares, incluso en hojas sueltas › Los demás › Los demás", None),
        ("48025620", "Papel y cartón de los tipos utilizados para escribir, imprimir u otros fines gráficos › En hojas de formato A4", None),
        ("48191000", "Cajas y demás envases de papel o cartón › Cajas de papel o cartón corrugado", None),
        ("61091000", "T-shirts y camisetas, de punto › De algodón", "p/st"),
        ("20091200", "Jugos de frutas u otros frutos o de hortalizas › Jugo de naranja › Sin congelar, de valor Brix inferior o igual a 20", None),
    ]
    for codigo, descripcion, unidad in mercancias:
        llamar("POST", "/codigos-mercancia", {"codigo": codigo, "descripcion": descripcion, "unidadSuplementaria": unidad})
    #    Mercancías peligrosas del ADR que se manejan. La lista entera se importa con la Tabla A que publica el Ministerio.
    peligrosas = {clave: llamar("POST", "/mercancias-peligrosas", datos)["id"] for clave, datos in {
        "pintura": {"numeroOnu": "1263", "designacion": "PINTURA", "clase": "3", "codigoClasificacion": "F1", "grupoEmbalaje": "II", "etiquetas": "3", "categoriaTransporte": 2, "codigoTunel": "D/E",
                    "cantidadLimitada": "5 L", "disposicionesEspeciales": "163 367 640D 650"},
        "contaminante": {"numeroOnu": "3082", "designacion": "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.", "clase": "9", "codigoClasificacion": "M6", "grupoEmbalaje": "III", "etiquetas": "9",
                         "categoriaTransporte": 3, "codigoTunel": "-", "cantidadLimitada": "5 L", "disposicionesEspeciales": "274 335 375 601"},
    }.items()}
    #    Los artículos nuevos toman de su familia lo que no traen (prefijo del código, clase, unidad, IVA, control de
    #    stock, margen objetivo…), y las subfamilias heredan lo que no fijan. «Merchandising» está de baja.
    familias = {}
    for clave, datos in [
        ("servicios", {"nombre": "Servicios profesionales", "codigo": "SERV", "clase": "Servicio", "controlarStock": False, "margenObjetivo": 40}),
        ("consultoria", {"nombre": "Consultoría", "codigo": "CONS", "padre": "servicios", "prefijoArticulos": "CONS-", "unidad": "h", "margenObjetivo": 45}),
        ("diseno", {"nombre": "Diseño", "codigo": "DIS", "padre": "servicios", "prefijoArticulos": "DIS-"}),
        ("formacion", {"nombre": "Formación", "codigo": "FORM", "clase": "Servicio", "controlarStock": False, "margenObjetivo": 40}),
        ("libros", {"nombre": "Libros y publicaciones", "codigo": "LIB", "codigoIvaDefecto": "IVA4", "prefijoArticulos": "LIB-", "clase": "Mercaderia",
                    "controlarStock": True, "margenObjetivo": 40, "comisionVenta": 2, "codigoIntrastat": "49019900", "paisOrigen": "ES",
                    "observaciones": "Los precios los fija la editorial: el margen se negocia en la compra."}),
        ("merchandising", {"nombre": "Merchandising", "codigo": "MERCH", "clase": "Mercaderia", "observaciones": "Se dejó de vender."}),
    ]:
        padre = datos.pop("padre", None)
        familias[clave] = llamar("POST", "/familias", {**datos, "padreId": familias[padre] if padre else None})["id"]
    llamar("POST", f"/familias/{familias['merchandising']}/baja")
    # Características: las que llevan los libros, en su orden (el idioma no puede faltar), y las que distinguen a una camiseta.
    caracteristicas = {}
    for clave, datos in [
        ("idioma", {"nombre": "Idioma", "valores": ["Español", "Inglés", "Valenciano"]}),
        ("encuadernacion", {"nombre": "Encuadernación", "valores": ["Rústica", "Tapa dura", "Grapado"], "admiteValoresNuevos": True}),
        ("paginas", {"nombre": "Páginas", "tipo": "Numero", "decimales": 0, "minimo": 1}),
        ("papel", {"nombre": "Gramaje del papel", "tipo": "Numero", "unidad": "g/m²", "decimales": 0, "minimo": 40, "maximo": 400}),
        ("fsc", {"nombre": "Papel certificado FSC", "tipo": "SiNo"}),
        ("edicion", {"nombre": "Fecha de edición", "tipo": "Fecha"}),
        ("talla", {"nombre": "Talla", "valores": ["S", "M", "L", "XL"]}),
        ("color", {"nombre": "Color", "valores": ["Azul marino", "Blanco"], "admiteValoresNuevos": True}),
    ]:
        caracteristicas[clave] = llamar("POST", "/caracteristicas", datos)["id"]
    llamar("PUT", f"/familias/{familias['libros']}", {"caracteristicas": [
        {"caracteristicaId": caracteristicas[c], "obligatoria": c == "idioma"} for c in ("idioma", "encuadernacion", "paginas", "fsc", "edicion")]})
    # Cuentas contables de la empresa: las subfamilias y los artículos heredan las de su familia, y los libros tienen una
    # cuenta propia para lo que se vende a la Administración. Las que no están en el plan se dan de alta al contabilizar.
    def cuentas(*filas):
        return {"cuentas": [{"uso": uso, "tipoTercero": tipo, "cuenta": cuenta} for uso, tipo, cuenta in filas]}
    llamar("PUT", f"/familias/{familias['servicios']}/cuentas", cuentas(("Ventas", None, "705")))
    llamar("PUT", f"/familias/{familias['formacion']}/cuentas", cuentas(("Ventas", None, "70501")))
    # Centros de coste: lo de cada familia va al suyo en las facturas y gastos que no indican otro (las subfamilias lo heredan).
    centros = {codigo: llamar("POST", "/centros-coste", {"codigo": codigo, "nombre": nombre})["id"]
               for codigo, nombre in [("ADM", "Administración"), ("PRY", "Proyectos y servicios"), ("PUB", "Publicaciones")]}
    for clave, centro in [("servicios", "PRY"), ("formacion", "PRY"), ("libros", "PUB")]:
        llamar("PUT", f"/familias/{familias[clave]}/cuentas", {"centroCosteId": centros[centro]})
    # Jefa de ventas, un vendedor que depende de ella y un agente externo que cobra por factura: su ficha de
    # acreedor (comisionista, mismo NIF y mismo sujeto) es la que recibirá sus facturas de comisiones. El agente
    # gana la comisión cuando el cliente paga (devengo al cobrar); los vendedores, al facturar.
    jefa = llamar("POST", "/comerciales", {"nombre": "Lucía Ferrer Vidal", "nifFiscal": "44444444A", "tipo": "Vendedor",
                                            "email": "lucia.ferrer@empresa.example", "comisionPorcentaje": 2})["id"]
    vendedor = llamar("POST", "/comerciales", {"nombre": "Pablo Sanz Mora", "nifFiscal": "33333333P", "tipo": "Vendedor",
                                                "email": "pablo.sanz@empresa.example", "comisionPorcentaje": 4, "responsableId": jefa,
                                                "comisiones": [{"familiaId": familias["diseno"], "porcentaje": 6}]})["id"]
    acreedor_agente = llamar("POST", "/proveedores", {"nombre": "Agentes Comerciales Mediterráneo SL", "nifFiscal": "B46222220",
                                                      "esAcreedor": True, "tipoAcreedor": "Comisionista", "codigoIvaDefecto": "IVA21",
                                                      "poblacion": "Valencia", "codigoPostal": "46004",
                                                      "formaPagoDefectoId": formas["transferencia30"]})["id"]
    agente = llamar("POST", "/comerciales", {"nombre": "Agentes Comerciales Mediterráneo SL", "nifFiscal": "B46222220", "tipo": "Agente",
                                              "email": "pedidos@acmediterraneo.example", "comisionPorcentaje": 5, "proveedorId": acreedor_agente, "devengo": "AlCobrar",
                                              "calle": "Calle de Colón 12", "codigoPostal": "46004", "poblacion": "Valencia",
                                              "comisiones": [{"familiaId": familias["formacion"], "porcentaje": 8}]})["id"]
    paso(f"{len(mercancias)} códigos de mercancía, {len(peligrosas)} mercancías peligrosas, 6 familias con lo que toman sus artículos nuevos (Consultoría y Diseño, subfamilias de Servicios profesionales; Libros, con su IVA del 4 %; una de baja) y 3 comerciales: "
         "jefa de ventas, vendedor que depende de ella y agente (comisión al cobrar) con su ficha de acreedor comisionista")

    # Tipos de cliente/proveedor: clasifican a los terceros para las reglas de contabilización, los cargos por
    # defecto y los informes. «Profesional» vale para clientes y proveedores; Minorista queda desactivado (ya no
    # se asigna, pero se conserva en quien lo lleve).
    print("Tipos de cliente/proveedor")
    tipos = {}
    for codigo, nombre, ambito, criterio in [
        ("EMP", "Empresa", "Cliente", "Sociedades con contrato de servicios."),
        ("PRO", "Profesional", "Ambos", "Autónomos y profesionales: sus facturas llevan retención de IRPF."),
        ("MAY", "Mayorista", "Cliente", "Compra por volumen con tarifa de mayorista."),
        ("HOR", "Hostelería", "Cliente", "Bares y restaurantes: cobro al contado y límite de riesgo prudente."),
        ("AAPP", "Administración pública", "Cliente", "Factura electrónica por FACe y pago a 30 días."),
        ("SUM", "Suministros", "Proveedor", "Luz, agua y telefonía: su gasto va a la cuenta 628."),
        ("MIN", "Minorista", "Cliente", "Sin uso desde que se dejó la venta en tienda."),
    ]:
        tipos[codigo] = llamar("POST", "/tipos-tercero", {"codigo": codigo, "nombre": nombre, "ambito": ambito,
                                                         "observaciones": criterio})["id"]
    llamar("PUT", f"/tipos-tercero/{tipos['MIN']}", {"activo": False})
    paso(f"{len(tipos)} tipos (uno para clientes y proveedores, uno desactivado)")
    llamar("PUT", f"/familias/{familias['libros']}/cuentas", cuentas(
        ("Ventas", None, "700"), ("Ventas", "Administración pública", "70001"), ("DevolucionVentas", None, "708"),
        ("Compras", None, "600"), ("DevolucionCompras", None, "608"), ("Existencias", None, "300")))
    paso("Cuentas contables de 3 familias: servicios (705), formación (70501) y libros (700/600/300, sus devoluciones y otra para la Administración), "
         "y 3 centros de coste: Administración, y los de servicios y formación, y de libros, por defecto")

    # 5) Clientes, cada uno con su comercial habitual y su tipo (Bar La Plaza no tiene comercial).
    print("Clientes")
    clientes = []
    sujetos = []
    for nombre, nif, email, irpf, forma, comercial, tipo in [
        ("Consultoría Nébula SL", "B12345674", "hola@nebula.example", 0, "recibo30", vendedor, "Empresa"),
        ("Marta Ruiz (autónoma)", "12345678Z", "marta@ruizdiseno.example", 15, "transferencia30", vendedor, "Profesional"),
        ("Talleres Ebro SA", "A58818501", "compras@talleresebro.example", 0, "recibo306090", agente, "Mayorista"),
        ("Bar La Plaza", "77889900D", "laplaza@example.com", 0, "efectivo", None, "Hostelería"),
        ("Ayuntamiento de Alcañiz", "P4400900I", "registro@alcaniz.example", 0, "transferencia30", jefa, "Administración pública"),
    ]:
        c = llamar("POST", "/clientes", {"nombre": nombre, "nifFiscal": nif, "email": email, "porcentajeIrpfDefecto": irpf,
                                         "formaPagoDefectoId": formas[forma], "comercialId": comercial, "tipo": tipo})
        clientes.append(c["id"])
        sujetos.append(c.get("sujetoId"))
    paso(f"{len(clientes)} clientes")
    # El bar pide que sus facturas digan el impuesto del plástico que ya se pagó por los envases que no fabrica la empresa.
    llamar("PUT", f"/clientes/{clientes[3]}", {"informarPlastico": True})
    # Comisión particular del agente con Talleres Ebro (3 % en todo lo que se le facture), además de la de Formación.
    llamar("PUT", f"/comerciales/{agente}", {"comisiones": [{"familiaId": familias["formacion"], "porcentaje": 8},
                                                            {"clienteId": clientes[2], "porcentaje": 3}]})
    paso("comisiones particulares: Diseño 6 % (vendedor), Formación 8 % y Talleres Ebro 3 % (agente)")
    # Riesgo: límites de crédito con el motivo de cada cambio y un aval bancario que respalda a Talleres Ebro.
    llamar("PUT", f"/clientes/{clientes[0]}/limite-riesgo", {"limite": 20000, "motivo": "Alta del cliente: contrato anual de consultoría"})
    llamar("PUT", f"/clientes/{clientes[2]}/limite-riesgo", {"limite": 6000, "motivo": "Alta del cliente"})
    llamar("PUT", f"/clientes/{clientes[2]}/limite-riesgo", {"limite": 9000, "motivo": "Amplía por volumen de pedidos con aval bancario"})
    llamar("PUT", f"/clientes/{clientes[2]}/avales", {"avales": [
        {"entidad": "Banco Demo (aval bancario)", "importe": 5000, "referencia": "AV-2026-014", "fechaVencimiento": f"{HOY.year + 1}-12-31"},
    ]})
    llamar("PUT", f"/clientes/{clientes[3]}/limite-riesgo", {"limite": 600, "motivo": "Hostelería: límite prudente hasta tener historial de pagos"})
    paso("3 clientes con límite de riesgo, 1 con aval")
    # Bancos: cuentas del sujeto; la predeterminada para cobros es la de domiciliación de sus recibos.
    if sujetos[0]:
        llamar("PUT", f"/sujetos/{sujetos[0]}/bancos", {"cuentas": [
            {"iban": "ES91 2100 0418 4502 0005 1332", "predeterminadaCobros": True, "predeterminadaPagos": True},
            {"iban": "ES70 0049 1500 0105 1234 5678", "notas": "Cuenta para anticipos"},
        ]})
    if sujetos[2]:
        llamar("PUT", f"/sujetos/{sujetos[2]}/bancos", {"cuentas": [
            {"iban": "ES43 3058 0099 0627 1234 5678", "titular": "Talleres Ebro SA", "predeterminadaCobros": True, "predeterminadaPagos": True},
        ]})
    paso("2 clientes con cuentas bancarias (entidad y BIC propuestos por el IBAN)")
    # Mandatos SEPA de esta empresa: Nébula domicilia en CORE y Talleres Ebro, como empresa, en B2B.
    # Sin referencia, cada uno toma la del NIF del deudor y un número (B12345674-001).
    firma = f"{HOY.year - 1}-11-10"
    if sujetos[0]:
        llamar("POST", f"/sujetos/{sujetos[0]}/mandatos", {"esquema": "Core", "tipo": "Recurrente", "fechaFirma": firma})
    if sujetos[2]:
        llamar("POST", f"/sujetos/{sujetos[2]}/mandatos", {"esquema": "B2B", "tipo": "Recurrente", "fechaFirma": firma, "notas": "El cliente lo registró en su banco (B2B)."})
    paso("2 mandatos SEPA firmados (CORE y B2B)")
    # Reparto: tres transportistas y tres rutas con sus días. Transportes Bajo Aragón (carretera) lleva su flota
    # frigorífica y sus conductores para la carta de porte y factura los portes con su ficha de acreedor (mismo NIF,
    # mismo sujeto); Ebro Express es una agencia y el reparto propio va con la furgoneta de la casa. Bar La Plaza y el
    # Ayuntamiento van en la ruta del Bajo Aragón por su ficha; Talleres Ebro, en la del Ebro, y su nave de Cuarte,
    # como dirección de envío.
    print("Reparto")
    acreedor_tba = llamar("POST", "/proveedores", {"nombre": "Transportes Bajo Aragón SL", "nifFiscal": "B44123453", "esAcreedor": True,
                                                   "tipoAcreedor": "Transportista", "codigoIvaDefecto": "IVA21", "codigoPostal": "44600",
                                                   "poblacion": "Alcañiz", "formaPagoDefectoId": formas["transferencia30"]})["id"]
    tba_ficha = llamar("POST", "/transportistas", {
        "nombre": "Transportes Bajo Aragón SL", "codigo": "TBA", "nifFiscal": "B44123453", "tipo": "Carretera", "autorizacion": "MDP-4412345",
        "telefono": "978 830 100", "email": "trafico@tbajoaragon.example", "proveedorId": acreedor_tba,
        "calle": "Polígono Las Horcas, parcela 7", "codigoPostal": "44600", "poblacion": "Alcañiz",
        "vehiculos": [
            {"matricula": "4521 KBD", "tipo": "Tractora", "marcaModelo": "Volvo FH 500", "taraKg": 8200, "mmaKg": 18000, "equipoAdr": True},
            {"matricula": "R-1837-BCF", "tipo": "Semirremolque", "marcaModelo": "Lamberet SR2", "taraKg": 8900, "mmaKg": 36000, "refrigerado": True},
            {"matricula": "7310 JHL", "tipo": "Rigido", "marcaModelo": "Iveco Eurocargo 120", "taraKg": 5600, "mmaKg": 12000, "refrigerado": True, "equipoAdr": True},
        ],
        "conductores": [
            {"nombre": "Javier Lahoz Pina", "documento": "12345678Z", "telefono": "629 410 220", "permiso": "C+E, CAP", "adrHasta": f"{HOY.year + 2}-05-31"},
            {"nombre": "Ion Popescu", "documento": "X1234567L", "telefono": "631 220 118", "permiso": "C, CAP"},
        ]})
    tba = tba_ficha["id"]
    ebx = llamar("POST", "/transportistas", {"nombre": "Logística Ebro Express SA", "codigo": "EBX", "nifFiscal": "A50123454", "tipo": "Agencia",
                                              "telefono": "976 500 200", "email": "operaciones@ebroexpress.example",
                                              "calle": "Plataforma Logística PLAZA, calle Osca 4", "codigoPostal": "50197", "poblacion": "Zaragoza"})["id"]
    llamar("POST", "/transportistas", {"nombre": "Reparto propio", "codigo": "PROPIO", "tipo": "Propio",
                                       "vehiculos": [{"matricula": "2468 LMN", "tipo": "Furgoneta", "marcaModelo": "Renault Master", "taraKg": 2100, "mmaKg": 3500}],
                                       "conductores": [{"nombre": "Andrés Gil Blasco", "documento": "87654321X", "telefono": "650 300 400", "permiso": "B"}]})
    ruta_ba = llamar("POST", "/zonas-reparto", {"nombre": "Ruta Bajo Aragón", "codigo": "R1", "diasReparto": [1, 3, 5], "orden": 1,
                                                 "transportistaId": tba, "observaciones": "Salida a las 7:30 desde el muelle 2. Avisar al cliente la víspera."})["id"]
    ruta_ebro = llamar("POST", "/zonas-reparto", {"nombre": "Ruta Valle del Ebro", "codigo": "R2", "diasReparto": [2, 4], "orden": 2,
                                                   "transportistaId": ebx, "observaciones": "Carga completa antes de las 8:00; entregas por la mañana."})["id"]
    llamar("POST", "/zonas-reparto", {"nombre": "Recogida en almacén", "codigo": "REC", "orden": 9,
                                      "observaciones": "El cliente recoge en nuestro almacén de 8:00 a 14:00."})
    for i in (3, 4):
        llamar("PUT", f"/clientes/{clientes[i]}", {"zonaRepartoId": ruta_ba})
    llamar("PUT", f"/clientes/{clientes[2]}", {"zonaRepartoId": ruta_ebro})
    if sujetos[2]:
        llamar("PUT", f"/sujetos/{sujetos[2]}/contactabilidad", {"telefono": "976 123 456", "direcciones": [
            {"uso": "Envio", "nombre": "Nave de Cuarte", "calle": "Polígono Valdeconsejo, nave 14", "codigoPostal": "50410",
             "poblacion": "Cuarte de Huerva", "provincia": "Zaragoza", "pais": "ES", "predeterminada": True,
             "contacto": "Jefe de almacén", "telefono": "976 503 040", "observaciones": "Descarga de 8:00 a 13:00 por el muelle trasero.",
             "zonaRepartoId": ruta_ebro},
        ]})
    # Domicilio y contacto de cada cliente: teléfonos, web, emails por uso y personas de contacto (salen en sus
    # fichas, en el listado de terceros y en su detalle imprimible).
    for i, (calle, cp, poblacion, provincia, contacto) in enumerate([
        ("Calle de Colón 24, 3.º B", "46004", "Valencia", "Valencia",
         {"telefono": "963 512 400", "web": "www.nebula.example",
          "comunicaciones": {"estado": "Acepta", "fecha": "2025-03-12", "origen": "Formulario de la web"},
          "emails": [{"email": "facturas@nebula.example", "uso": "Facturas", "descripcion": "Administración"}],
          "contactos": [{"nombre": "Elena Navarro Gil", "cargo": "Directora financiera", "telefono": "963 512 401",
                         "email": "elena.navarro@nebula.example", "principal": True},
                        {"nombre": "Sergio Martí", "cargo": "Responsable de proyectos", "movil": "655 210 330"}]}),
        ("Calle Mayor 8", "44600", "Alcañiz", "Teruel",
         {"movil": "676 120 450", "comunicaciones": {"estado": "Rechaza", "fecha": "2025-06-02", "origen": "Lo pidió por teléfono"}}),
        ("Avenida de Navarra 120", "50011", "Zaragoza", "Zaragoza",
         {"telefono": "976 123 456", "fax": "976 123 459", "web": "www.talleresebro.example",
          "comunicaciones": {"estado": "Acepta", "fecha": "2024-11-20", "origen": "Cláusula del contrato de suministro"},
          "emails": [{"email": "administracion@talleresebro.example", "uso": "Facturas"},
                     {"email": "compras@talleresebro.example", "uso": "Pedidos"}],
          "contactos": [{"nombre": "Jorge Lahoz Ibáñez", "cargo": "Jefe de compras", "departamento": "Compras", "telefono": "976 123 457",
                         "email": "jorge.lahoz@talleresebro.example", "principal": True}]}),
        ("Plaza de España 3", "44600", "Alcañiz", "Teruel",
         {"telefono": "978 870 112", "movil": "609 455 210",
          "contactos": [{"nombre": "Pilar Gimeno", "cargo": "Encargada", "movil": "609 455 210", "principal": True}]}),
        ("Plaza de España 1", "44600", "Alcañiz", "Teruel",
         {"telefono": "978 870 565", "web": "www.alcaniz.example",
          "contactos": [{"nombre": "Ana Belén Royo", "cargo": "Interventora", "departamento": "Intervención", "telefono": "978 870 566",
                         "email": "intervencion@alcaniz.example", "principal": True}]}),
    ]):
        llamar("PUT", f"/clientes/{clientes[i]}", {"calle": calle, "codigoPostal": cp, "poblacion": poblacion, "provincia": provincia})
        if sujetos[i]:
            llamar("PUT", f"/sujetos/{sujetos[i]}/contactabilidad", contacto)
    paso("domicilio, teléfonos, emails por uso y personas de contacto de los 5 clientes; 2 aceptan publicidad por email y 1 no")
    paso("3 transportistas (carretera con flota frigorífica, conductores y acreedor de portes; agencia; medios propios) y "
         "3 rutas de reparto (L-X-V, M-J y recogida); 3 clientes en ruta y 1 nave de envío")
    # Cartas de porte (documento de control): a la nave de Talleres Ebro con la tractora, el semirremolque y el conductor
    # de la ficha de TBA; por agencia al Ayuntamiento; una con transportista escrito a mano a la que le faltan datos, y
    # una anulada. La primera tiene emitido su DeCA y después cambió el muelle de descarga. La dirección de descarga es de
    # ejemplo: en una instalación de verdad se pone la suya en Parámetros > Ajustes > Transporte.
    llamar("PUT", "/parametros/ajustes", [{"clave": "transporte.direccion_deca", "ambito": "empresa", "valor": "https://erp.demo.example"}])
    vehiculo_tba = {v["matricula"]: v["id"] for v in tba_ficha.get("vehiculos", [])}
    conductor_tba = {c["nombre"]: c["id"] for c in tba_ficha.get("conductores", [])}
    hoy = HOY.isoformat()
    con_deca = llamar("POST", "/cartas-porte", {
        "destinatarioClienteId": clientes[2], "transportistaId": tba, "vehiculoId": vehiculo_tba.get("4521KBD"),
        "remolqueId": vehiculo_tba.get("R1837BCF"), "conductorId": conductor_tba.get("Javier Lahoz Pina"), "fechaCarga": hoy,
        "portes": "Pagados", "observaciones": "Descarga por el muelle trasero de 8:00 a 13:00. Avisar al jefe de almacén.",
        "lineas": [
            {"descripcion": "Stand modular para feria (paneles y estructura)", "bultos": 12, "pesoKg": 840, "embalaje": "Palé", "lote": "FER-2026-04"},
            {"descripcion": "Material promocional impreso", "bultos": 20, "pesoKg": 262.5, "embalaje": "Caja"},
        ]})
    llamar("POST", f"/cartas-porte/{con_deca['id']}/deca")
    llamar("PUT", f"/cartas-porte/{con_deca['id']}", {
        "observaciones": "Descarga por el muelle 3 de 8:00 a 13:00. Avisar al jefe de almacén.",
        "motivoCambio": "El muelle trasero está en obras."})
    llamar("POST", "/cartas-porte", {
        "destinatarioClienteId": clientes[4], "transportistaId": ebx, "fechaCarga": hoy, "portes": "Pagados",
        "lugarDestino": "Plaza de España 1, 44600 Alcañiz (Teruel)",
        "lineas": [{"descripcion": "Documentación y material del curso de formación", "bultos": 3, "pesoKg": 45, "embalaje": "Caja"}]})
    llamar("POST", "/cartas-porte", {
        "destinatarioClienteId": clientes[3], "transportistaNombre": "Transportes Martín (autónomo)", "fechaCarga": hoy,
        "lineas": [{"descripcion": "Expositor de mostrador", "bultos": 1, "pesoKg": 18, "embalaje": "Caja"}]})
    anulada = llamar("POST", "/cartas-porte", {
        "destinatarioClienteId": clientes[0], "transportistaId": ebx, "fechaCarga": hoy,
        "lineas": [{"descripcion": "Equipos para el taller de consultoría", "bultos": 2, "pesoKg": 30, "embalaje": "Caja"}]})
    llamar("POST", f"/cartas-porte/{anulada['id']}/anular", {"motivo": "El cliente recoge el material en nuestras oficinas."})
    paso("4 cartas de porte: con tractora, semirremolque y conductor de TBA y su DeCA emitido y modificado; por agencia; con datos pendientes; anulada")

    # Fabricantes y marcas de los artículos. Uno de fuera de la UE, sin su responsable en ella: la ficha avisa de que falta.
    print("Marcas y fabricantes")
    fabricantes = {f["nombre"]: llamar("POST", "/fabricantes", f)["id"] for f in [
        {"nombre": "Gráficas Levante", "nif": "B03115508", "direccion": "Calle de la Imprenta 14", "codigoPostal": "03008", "poblacion": "Alicante", "pais": "ES",
         "telefono": "965 100 200", "email": "produccion@graficaslevante.example", "web": "www.graficaslevante.example"},
        {"nombre": "Papelera del Ebro", "direccion": "Polígono Malpica, calle F 12", "codigoPostal": "50016", "poblacion": "Zaragoza", "pais": "ES",
         "email": "calidad@papeleraebro.example"},
        {"nombre": "Anatolia Textil", "direccion": "Sanayi Caddesi 12", "codigoPostal": "16140", "poblacion": "Bursa", "pais": "TR", "email": "export@anatoliatextil.example",
         "observaciones": "Pedir el certificado de composición con cada partida."},
    ]}
    for m in [{"nombre": "Ediciones Levante", "fabricanteId": fabricantes["Gráficas Levante"], "propia": True, "web": "www.edicioneslevante.example"},
              {"nombre": "Folia", "sinonimos": "Folia Papel, Papeles Folia", "fabricanteId": fabricantes["Papelera del Ebro"]},
              {"nombre": "Básica", "fabricanteId": fabricantes["Anatolia Textil"]}]:
        llamar("POST", "/marcas", m)

    # 6) Artículos, con su familia (la que decide la comisión de cada línea). El fabricante lo toman de su marca.
    print("Artículos")
    productos = {}
    for nombre, ref, precio, iva, familia in [
        ("Hora de consultoría", "CONS-H", 60, "IVA21", "consultoria"),
        ("Diseño de marca", "DIS-MARCA", 900, "IVA21", "diseno"),
        ("Mantenimiento mensual", "MANT-MES", 150, "IVA21", "servicios"),
        ("Curso de formación", "CURSO", 300, "IVA21", "formacion"),
        ("Libro técnico", "LIBRO", 24, None, "libros"),  # sin IVA: el de su familia
        ("Menú del día", "MENU", 13, "IVA10", None),
    ]:
        # Precio de compra ~55% del de venta (para que el informe de beneficio muestre margen).
        productos[ref] = llamar("POST", "/productos", {"nombre": nombre, "referencia": ref, "precioUnitario": precio,
                                                      "precioCompra": round(precio * 0.55, 2), "codigoIva": iva, "clase": "Mercaderia" if ref == "LIBRO" else "Servicio",
                                                      "familiaId": familias[familia] if familia else None})["id"]
    # Fichas con más datos: descripciones, alias de búsqueda, logística y stock (PUT solo cambia lo que se manda).
    llamar("PUT", f"/productos/{productos['CONS-H']}", {
        "descripcionCorta": "Hora consultoría", "alias": "asesoría", "unidad": "h", "seCompra": False,
        "descripcion": "Hora de consultoría de un técnico sénior, presencial o en remoto. Desplazamiento aparte.",
        "observaciones": "Facturar por medias horas."})
    llamar("PUT", f"/productos/{productos['LIBRO']}", {
        "descripcionCorta": "Libro técnico", "alias": "manual", "codigoBarras": "9788412345674", "marca": "Ediciones Levante",
        "pesoNeto": 0.62, "pesoBruto": 0.7, "alto": 24, "ancho": 17, "fondo": 2.5, "paisOrigen": "ES", "codigoIntrastat": "49019900",
        "controlarStock": True, "nombreEnIdiomas": {"en": "Technical book", "fr": "Livre technique"}})
    llamar("POST", f"/productos/{productos['LIBRO']}/stock", {"tipo": "Entrada", "cantidad": 120, "motivo": "Primera edición"})
    llamar("PUT", f"/productos/{productos['LIBRO']}/niveles-stock", {"minimo": 20, "maximo": 150, "plazoEntregaDias": 10, "stockSeguridad": 5})
    # Lo que había al empezar el año: con su fecha, el kardex, la rotación y lo que valían las existencias a un día tienen sentido.
    general = llamar("GET", "/inventario/almacenes")[0]["id"]

    def habia(articulo, cantidad):
        llamar("POST", "/inventario/entrada", {"productoId": articulo, "almacenId": general, "cantidad": cantidad, "motivo": "Existencias iniciales", "fecha": f"{HOY.year}-01-01"})
    # Uno con sus envases: se vende por paquetes, se compra por cajas de 5 y llega en palés de 40 cajas. El paquete lleva su
    # EAN-13 y la caja su DUN-14. Está por debajo del mínimo: la reposición propone pedirlo en cajas a la papelería.
    papel = llamar("POST", "/productos", {
        "nombre": "Papel A4 80 g", "referencia": "PAPEL-A4", "clase": "Mercaderia", "precioUnitario": 5.2, "precioCompra": 3.1, "codigoIva": "IVA21",
        "descripcionCorta": "Papel A4 500 h", "alias": "folios, resma", "unidad": "paquete", "unidadCompra": "caja", "pesoNeto": 2.5, "pesoBruto": 2.53,
        "marca": "Folia", "codigoIntrastat": "48025620", "paisOrigen": "PT", "nombreEnIdiomas": {"en": "A4 paper 80 gsm"},
        "unidades": [{"unidad": "caja", "cantidad": 5, "tara": 0.35}, {"unidad": "palé", "cantidad": 40, "enUnidad": "caja", "tara": 22}],
        "codigosBarras": [{"codigo": "8412345671012", "principal": True}, {"codigo": "18412345671019", "unidad": "caja"}],
        "controlarStock": True})["id"]
    habia(papel, 12)
    llamar("PUT", f"/productos/{papel}/niveles-stock", {"minimo": 25, "maximo": 100, "plazoEntregaDias": 2, "stockSeguridad": 15})
    # Con solo el nombre y los precios: el código (LIB-0001), el IVA, la clase, el control de stock, el código de mercancía y el
    # país salen de su familia. Su margen queda por debajo del objetivo de la familia.
    cuaderno = llamar("POST", "/productos", {"nombre": "Cuaderno de ejercicios", "precioUnitario": 9, "precioCompra": 6.5, "familiaId": familias["libros"],
                                             "marca": "Ediciones Levante"})["id"]
    # Valores de las características, con su fecha: el libro pasó de rústica a tapa dura y queda en su histórico.
    def valores(articulo, desde, **v):
        llamar("PUT", f"/productos/{articulo}/caracteristicas", {"desde": desde, "valores": [{"caracteristicaId": caracteristicas[c], "valor": x} for c, x in v.items()]})
    valores(productos["LIBRO"], "2025-02-03", idioma="Español", encuadernacion="Rústica", paginas="312", fsc="Sí", edicion="2025-01-20")
    valores(productos["LIBRO"], "2026-01-12", encuadernacion="Tapa dura", paginas="328", edicion="2026-01-08")
    valores(cuaderno, "2025-09-01", idioma="Español", encuadernacion="Grapado", paginas="64", fsc="No")
    valores(papel, "2025-01-01", papel="80", fsc="Sí")
    # Un artículo con variantes: una por cada combinación de talla y color, con su código (CAMISETA-0001…).
    camiseta = llamar("POST", "/productos", {"nombre": "Camiseta de formación", "referencia": "CAMISETA", "clase": "Mercaderia", "precioUnitario": 12, "precioCompra": 5.4,
                                             "codigoIva": "IVA21", "controlarStock": True, "marca": "Básica",
                                             "codigoIntrastat": "61091000", "paisOrigen": "TR", "pesoNeto": 0.16})["id"]
    variantes = llamar("POST", f"/productos/{camiseta}/variantes/combinar", {"ejes": [
        {"caracteristicaId": caracteristicas["talla"], "valores": ["S", "M", "L"]}, {"caracteristicaId": caracteristicas["color"], "valores": ["Azul marino", "Blanco"]}]})["creadas"]
    for i, v in enumerate(variantes):
        habia(v["id"], 10 + 5 * (i % 3))
    # Un envase que solo se compra (sin peso ni origen: sale en «Artículos incompletos»), un lote compuesto y un artículo de baja. Sin código, toman el siguiente número.
    caja = llamar("POST", "/productos", {"nombre": "Caja de cartón 40x30x20", "clase": "Envase", "precioUnitario": 0, "precioCompra": 0.85,
                                         "codigoIva": "IVA21", "seVende": False, "codigoIntrastat": "48191000"})["id"]
    lote = productos["LOTE-FORM"] = llamar("POST", "/productos", {"nombre": "Lote de formación", "referencia": "LOTE-FORM", "clase": "ProductoTerminado", "precioUnitario": 65,
                                         "precioCompra": 27.25, "codigoIva": "IVA21", "seCompra": False,
                                         "descripcion": "Dos ejemplares del libro técnico en su caja."})["id"]
    llamar("PUT", f"/productos/{papel}/cuentas", cuentas(("Ventas", None, "700"), ("Compras", None, "600"), ("Existencias", None, "328"), ("Consumo", None, "62900001")))
    llamar("PUT", f"/productos/{caja}/cuentas", cuentas(("Compras", None, "602")))
    # El lote se prepara y se guarda: de cada 20 cajas se rompe una, y su coste sale de lo que lleva.
    llamar("PUT", f"/productos/{lote}/composicion", {"tipo": "Fabricacion", "costeSegunComponentes": True, "componentes": [
        {"componenteId": productos["LIBRO"], "cantidad": 2}, {"componenteId": caja, "cantidad": 1, "merma": 5}]})
    # Un kit: se vende como uno, un 10 % más barato que por separado, y salen del almacén sus componentes.
    pack = productos["PACK-BIENV"] = llamar("POST", "/productos", {"nombre": "Pack de bienvenida", "referencia": "PACK-BIENV", "clase": "Mercaderia", "precioUnitario": 0, "codigoIva": "IVA21", "seCompra": False,
                                         "descripcion": "Libro técnico, camiseta blanca de la talla M y su caja."})["id"]
    blanca = next(v["id"] for v in variantes if "M" in v["variante"] and "Blanco" in v["variante"])
    llamar("PUT", f"/productos/{pack}/composicion", {"tipo": "Kit", "precioSegunComponentes": True, "ajustePrecio": -10, "desglosarEnDocumentos": True, "componentes": [
        {"componenteId": productos["LIBRO"], "cantidad": 1}, {"componenteId": blanca, "cantidad": 1}, {"componenteId": caja, "cantidad": 1}]})
    antiguo = llamar("POST", "/productos", {"nombre": "Mantenimiento trimestral", "referencia": "MANT-TRI", "clase": "Servicio", "precioUnitario": 400,
                                            "codigoIva": "IVA21", "observaciones": "Sustituido por el mantenimiento mensual."})["id"]
    llamar("POST", f"/productos/{antiguo}/baja")
    # Mercancía peligrosa: el esmalte va en cantidad limitada, en cajas de 4 botes; el fungicida en garrafas de 20 litros cumple el
    # ADR entero, y al de 5 litros le falta decir qué contiene y cuánto (sale en «Artículos peligrosos»).
    esmalte = llamar("POST", "/productos", {
        "nombre": "Esmalte sintético blanco 4 l", "referencia": "ESMALTE-4L", "clase": "Mercaderia", "precioUnitario": 38, "precioCompra": 21.5, "codigoIva": "IVA21", "unidad": "bote", "pesoNeto": 5, "pesoBruto": 5.4,
        "alto": 19, "ancho": 18, "fondo": 18, "unidades": [{"unidad": "caja", "cantidad": 4, "tara": 0.45, "volumen": 27.4}], "unidadBulto": "caja", "controlarStock": True,
        "mercanciaPeligrosaId": peligrosas["pintura"], "adrRegimen": "CantidadLimitada", "adrCantidad": 4})["id"]
    fungicida = llamar("POST", "/productos", {
        "nombre": "Fungicida de cobre 20 l", "referencia": "FUNG-20L", "clase": "Mercaderia", "precioUnitario": 96, "precioCompra": 61, "codigoIva": "IVA10", "unidad": "garrafa", "pesoNeto": 25.6, "pesoBruto": 26.7,
        "volumen": 24.5, "unidades": [{"unidad": "palé", "cantidad": 32, "tara": 22, "volumen": 1150}], "controlarStock": True,
        "mercanciaPeligrosaId": peligrosas["contaminante"], "adrRegimen": "Completo", "adrNombreTecnico": "oxicloruro de cobre", "adrCantidad": 20})["id"]
    for articulo, cantidad in ((esmalte, 40), (fungicida, 64)):
        habia(articulo, cantidad)
    llamar("POST", "/productos", {"nombre": "Fungicida de cobre 5 l", "referencia": "FUNG-5L", "clase": "Mercaderia", "precioUnitario": 29, "precioCompra": 18.2, "codigoIva": "IVA10", "unidad": "garrafa",
                                  "mercanciaPeligrosaId": peligrosas["contaminante"]})
    # Con plástico: la tarrina la fabrica la empresa, y al facturarla se añade el impuesto de los envases por lo que no es reciclado; el
    # film se compra, así que ya lo pagó quien lo vendió.
    productos["TARRINA"] = llamar("POST", "/productos", {
        "nombre": "Tarrina de plástico 500 ml", "referencia": "TARRINA-500", "clase": "ProductoTerminado", "precioUnitario": 0.16, "precioCompra": 0.07, "codigoIva": "IVA21", "pesoNeto": 0.018, "controlarStock": True,
        "plastico": {"clave": "Envase", "kg": 0.018, "kgReciclado": 0.0054, "regimen": "Sujeto", "certificado": "UNE-EN 15343, certificado 2026/0148", "fabricado": True}})["id"]
    film = llamar("POST", "/productos", {
        "nombre": "Film estirable 500 mm", "referencia": "FILM-500", "clase": "Envase", "precioUnitario": 9.8, "precioCompra": 6.4, "codigoIva": "IVA21", "unidad": "bobina", "pesoNeto": 2.4, "pesoBruto": 2.6,
        "controlarStock": True, "plastico": {"clave": "Envase", "kg": 2.4, "regimen": "Sujeto", "fabricado": False}})["id"]
    bandeja = llamar("POST", "/productos", {
        "nombre": "Bandeja para fruta", "referencia": "BANDEJA-F", "clase": "Envase", "precioUnitario": 0.11, "precioCompra": 0.05, "codigoIva": "IVA21", "pesoNeto": 0.012,
        "controlarStock": True, "plastico": {"clave": "Envase", "kg": 0.012, "regimen": "Sujeto", "fabricado": False}})["id"]
    for articulo, cantidad in ((film, 60), (bandeja, 5000)):
        habia(articulo, cantidad)
    # Lo que se fabrica entra en el almacén el día en que se fabrica: de ahí sale la contabilidad de los envases.
    planta = llamar("GET", "/inventario/almacenes")[0]["id"]
    for mes, dia, cantidad, orden in ((1, 10, 12000, "OF-0107"), (7, 2, 8000, "OF-0318")):
        llamar("POST", "/inventario/entrada", {"productoId": productos["TARRINA"], "almacenId": planta, "cantidad": cantidad, "motivo": "Producción", "referencia": orden,
                                               "fecha": min(date(HOY.year, mes, dia), HOY).isoformat()})
    # Papel que gasta la propia oficina: sale del almacén a su coste, para su centro de coste.
    for sitio in llamar("GET", f"/inventario/stock/producto/{papel}")[:1]:
        llamar("POST", "/inventario/consumo", {"productoId": papel, "almacenId": sitio["almacenId"], "ubicacionId": sitio["ubicacionId"], "lote": sitio["lote"],
                                               "cantidad": 2, "centroCosteId": centros["ADM"], "motivo": "Papel para la oficina"})
    paso("18 artículos: servicios, mercadería con stock, uno con todo lo de su familia, una camiseta con 6 variantes de talla y color, papel por paquetes, cajas y palés con sus códigos de barras, envase que no se vende, lote compuesto, tres que son mercancía peligrosa, tres con plástico y uno de baja (papel y cajas, con sus cuentas contables), los libros con sus características y su histórico, y un consumo interno")

    anio = HOY.year
    mes_actual = HOY.month

    # 6b) Tarifas de venta: la de por defecto, con el IVA incluido, una oferta este mes y la subida de enero; la de mayorista, por cajas y por
    #     cantidad, con descuento en los libros y en todo lo demás, y sus precios del año que viene ya puestos; y otra en dólares.
    print("Tarifas")
    fin_mes = (date(anio + mes_actual // 12, mes_actual % 12 + 1, 1) - timedelta(days=1)).isoformat()
    def poner(tarifa, precios, **linea):
        llamar("PUT", f"/tarifas/{tarifa}/precios", {**linea, "precios": precios})
    pvp = llamar("POST", "/tarifas", {"codigo": "PVP", "nombre": "Venta al público", "descripcion": "Precios de tienda, con el IVA incluido.",
                                      "esDefecto": True, "preciosConIva": True})["id"]
    poner(pvp, [{"precio": 14.95}], productoId=camiseta)
    poner(pvp, [{"precio": 24.95}, {"precio": 24.95, "descuento": 15, "desde": f"{anio}-{mes_actual:02d}-01", "hasta": fin_mes}], productoId=productos["LIBRO"])
    llamar("POST", f"/tarifas/{pvp}/calcular", {"partida": "Suyo", "modo": "Porcentaje", "valor": 3, "desde": f"{anio + 1}-01-01", "multiplo": 1, "menos": 0.05, "haciaArriba": True,
                                                "previsualizar": False})
    mayorista = llamar("POST", "/tarifas", {"codigo": "MAY", "nombre": "Mayorista", "descripcion": "Clientes que compran por volumen.", "permiteCambiarPrecio": False})["id"]
    poner(mayorista, [{"descuento": 5}])
    poner(mayorista, [{"descuento": 12}, {"descuento": 15, "cantidadDesde": 25}], familiaId=familias["libros"])
    poner(mayorista, [{"precio": 24}, {"precio": 22.5, "cantidadDesde": 10}, {"precio": 21, "cantidadDesde": 40},
                      {"precio": 24.8, "desde": f"{anio + 1}-01-01"}, {"precio": 23.25, "cantidadDesde": 10, "desde": f"{anio + 1}-01-01"}], productoId=papel, unidad="caja")
    for divisa, por_euro, otro in (("USD", 1.087, 1.0925), ("GBP", 0.8405, 0.8462)):
        llamar("POST", "/tipos-cambio", {"divisa": divisa, "fecha": f"{anio}-01-01", "porEuro": por_euro})
        llamar("POST", "/tipos-cambio", {"divisa": divisa, "fecha": f"{anio}-{mes_actual:02d}-01", "porEuro": otro})
    exportacion = llamar("POST", "/tarifas", {"codigo": "USD", "nombre": "Exportación", "descripcion": "Ventas en dólares.", "divisa": "USD"})["id"]
    poner(exportacion, [{"precio": 27.5}], productoId=productos["LIBRO"])
    llamar("PUT", f"/clientes/{clientes[2]}", {"tarifaId": mayorista})
    paso("3 tarifas de venta: la de por defecto, con IVA, una oferta hasta fin de mes y un 3 % más desde enero; mayorista, por cajas, tramos y familia, para Talleres Ebro; y en dólares")
    # Precios especiales: los de Talleres Ebro se aplican antes que su tarifa (el papel, a un precio cerrado; en libros, un 3 % más
    # de descuento, que se suma al de mayorista). La hostelería tiene un 4 % en todo.
    especiales = {"clienteId": clientes[2], "soloEmpresa": False}
    llamar("PUT", "/precios-especiales", {**especiales, "fechaInicio": f"{anio}-01-01", "fechaFin": f"{anio + 1}-12-31", "permiteCambiarPrecio": False,
                                          "notas": f"Acuerdo {anio}: precio del papel cerrado para dos años."})
    llamar("PUT", "/precios-especiales/precios", {**especiales, "productoId": papel, "unidad": "caja", "precios": [{"precio": 21.5}, {"precio": 20.25, "cantidadDesde": 20}]})
    llamar("PUT", "/precios-especiales/precios", {**especiales, "familiaId": familias["libros"], "precios": [{"descuento": 3}]})
    llamar("PUT", "/precios-especiales/precios", {"tipoClienteId": tipos["HOR"], "soloEmpresa": False, "precios": [{"descuento": 4}]})
    paso("precios especiales: papel a precio cerrado y 3 % más en libros para Talleres Ebro, y 4 % en todo para la hostelería")
    # Cómo llaman a los artículos: Talleres Ebro tiene su código para casi todo y cambia el del papel el año que viene; la hostelería,
    # para la camiseta del uniforme.
    suyo = {"clienteId": clientes[2]}
    llamar("POST", "/referencias-cliente", {**suyo, "productoId": papel, "codigo": "OF-00417", "nombre": "Papel A4 80 g, paquete", "codigoBarras": "8437000417002", "notas": "Su código va también en el albarán."})
    llamar("POST", "/referencias-cliente", {**suyo, "productoId": papel, "codigo": "3010-0417", "nombre": "Papel A4 80 g, paquete", "desde": f"{anio + 1}-01-01"})
    llamar("POST", "/referencias-cliente", {**suyo, "productoId": productos["LIBRO"], "codigo": "FOR-0032"})
    llamar("POST", "/referencias-cliente", {**suyo, "productoId": productos["MANT-MES"], "codigo": "SRV-0005", "nombre": "Mantenimiento de equipos, mes"})
    llamar("POST", "/referencias-cliente", {"tipoClienteId": tipos["HOR"], "productoId": camiseta, "codigo": "UNIF-01", "nombre": "Camiseta de uniforme"})
    paso("5 referencias de cliente: los códigos y nombres de Talleres Ebro, con uno que cambia en enero, y el de la hostelería")

    # 7) Facturas repartidas por el año (para poblar informes y trimestres). Vencen según la forma de pago de
    #    cada cliente (los días de la tabla solo cuentan si no tuviera); la de Bar La Plaza, en efectivo, se cobra al emitir.
    #    Cada factura lleva el comercial habitual del cliente y cada línea, el % de comisión que le toca por su artículo.
    print("Facturas")
    plan = [
        # (mes, día, cliente, descripción, cantidad, precio, iva, irpf, díasVenc, artículo)
        (1, 12, 0, "Consultoría enero", 20, 60, "IVA21", 0, 30, "CONS-H"),
        (1, 28, 1, "Diseño de marca", 1, 900, "IVA21", 15, 15, "DIS-MARCA"),
        (2, 10, 2, "Mantenimiento Q1", 3, 150, "IVA21", 0, 30, "MANT-MES"),
        (2, 24, 3, "Tarrina de plástico 500 ml", 4000, 0.16, "IVA21", 0, 0, "TARRINA"),
        (3, 5, 3, "Curso de formación", 1, 300, "IVA21", 0, 0, "CURSO"),
        (3, 22, 0, "Consultoría marzo", 12, 60, "IVA21", 0, 30, "CONS-H"),
        (4, 8, 4, "Servicios abril", 25, 60, "IVA21", 0, 60, "CONS-H"),
        (5, 15, 1, "Diseño folleto", 1, 450, "IVA21", 15, 30, "DIS-MARCA"),
        (6, 3, 2, "Mantenimiento Q2", 3, 150, "IVA21", 0, 30, "MANT-MES"),
        (6, 27, 3, "Menús evento", 40, 13, "IVA10", 0, 15, "MENU"),
        (7, 9, 0, "Consultoría julio", 18, 60, "IVA21", 0, 30, "CONS-H"),
        (7, 21, 3, "Tarrina de plástico 500 ml", 6000, 0.16, "IVA21", 0, 0, "TARRINA"),
        (8, 4, 4, "Formación equipo", 2, 300, "IVA21", 0, 30, "CURSO"),
        (9, 1, 1, "Rediseño web", 1, 1200, "IVA21", 15, 30, "DIS-MARCA"),
    ]
    # Las del año anterior, ya cobradas: con ellas los análisis tienen con qué comparar.
    plan_anterior = [
        (1, 14, 0, "Consultoría enero", 14, 55, "IVA21", 0, 30, "CONS-H"),
        (2, 6, 2, "Mantenimiento Q1", 3, 140, "IVA21", 0, 30, "MANT-MES"),
        (3, 11, 4, "Curso de formación", 2, 280, "IVA21", 0, 30, "CURSO"),
        (3, 25, 0, "Consultoría marzo", 16, 55, "IVA21", 0, 30, "CONS-H"),
        (4, 9, 1, "Diseño de catálogo", 1, 1350, "IVA21", 15, 30, "DIS-MARCA"),
        (5, 20, 4, "Servicios mayo", 12, 55, "IVA21", 0, 60, "CONS-H"),
        (6, 4, 2, "Mantenimiento Q2", 3, 140, "IVA21", 0, 30, "MANT-MES"),
        (6, 28, 3, "Menús evento", 55, 12, "IVA10", 0, 0, "MENU"),
        (7, 10, 0, "Consultoría julio", 24, 55, "IVA21", 0, 30, "CONS-H"),
        (9, 3, 1, "Diseño folleto", 1, 420, "IVA21", 15, 30, "DIS-MARCA"),
        (10, 15, 3, "Curso de formación", 1, 280, "IVA21", 0, 0, "CURSO"),
        (11, 5, 0, "Consultoría noviembre", 10, 55, "IVA21", 0, 30, "CONS-H"),
        (12, 2, 4, "Servicios diciembre", 18, 55, "IVA21", 0, 15, "CONS-H"),
    ]
    for mes, dia, ci, desc, cant, precio, iva, irpf, venc, ref in plan_anterior:
        f = llamar("POST", "/facturas", {
            "clienteId": clientes[ci], "diasVencimiento": venc, "fechaEmision": f"{anio - 1}-{mes:02d}-{dia:02d}", "porcentajeIrpf": irpf,
            "lineas": [{"productoId": productos[ref], "descripcion": desc, "cantidad": cant,
                        "precioUnitario": None if ci == 2 else precio, "costeUnitario": round(precio * 0.58, 2), "codigoIva": iva}],
        })
        if ci != 3:  # Bar La Plaza paga en efectivo: se cobró al emitirla
            llamar("POST", "/cobros", {"facturaId": f["id"], "importe": f["total"], "metodo": "Transferencia", "fecha": (date(anio - 1, mes, dia) + timedelta(days=venc)).isoformat()})
    paso(f"{len(plan_anterior)} facturas del año anterior, cobradas")
    facturas = []
    fechas_cobro = []  # el día que vence cada una (o hoy, si aún no ha llegado): se cobran ese día
    for mes, dia, ci, desc, cant, precio, iva, irpf, venc, ref in plan:
        if mes > mes_actual:
            continue  # no sembramos facturas con fecha futura
        f = llamar("POST", "/facturas", {
            "clienteId": clientes[ci],
            "diasVencimiento": venc,
            "fechaEmision": f"{anio}-{mes:02d}-{dia:02d}",
            "porcentajeIrpf": irpf,
            "lineas": [{"productoId": productos[ref], "descripcion": desc, "cantidad": cant,
                        # La tarifa de Talleres Ebro no deja cambiar los precios: lleva los suyos.
                        "precioUnitario": None if ci == 2 else precio, "costeUnitario": round(precio * 0.55, 2), "codigoIva": iva}],
        })
        facturas.append(f)
        fechas_cobro.append(min(date(anio, mes, dia) + timedelta(days=venc), HOY).isoformat())
    paso(f"{len(facturas)} facturas emitidas")

    # 8) Cobros: cobramos casi todas menos las 2 últimas (para dejar cartera pendiente), cada una el día que
    #    vence, y una la dejamos a medias (cobro parcial). Las que ya se cobraron al emitir (efectivo) no se tocan.
    print("Cobros")
    cobradas = 0
    for i, f in enumerate(facturas):
        pendientes = i >= len(facturas) - 2
        if pendientes or f.get("clienteId") == clientes[3]:
            continue  # las de Bar La Plaza (efectivo) se cobraron al emitirlas
        importe = f["total"]
        metodo = "Transferencia"
        if i == len(facturas) - 3:  # una parcial
            importe = round(f["total"] / 2, 2)
        llamar("POST", "/cobros", {"facturaId": f["id"], "importe": importe, "metodo": metodo, "fecha": fechas_cobro[i]})
        cobradas += 1
    paso(f"{cobradas} cobros (1 parcial; 2 facturas quedan pendientes en cartera)")

    # 8b) Liquidaciones de comisiones del primer trimestre (si ya ha terminado): al vendedor, lo facturado; al agente,
    #     lo cobrado, con su factura de comisiones registrada como gasto en su ficha de acreedor (IVA de la ficha).
    #     Lo que va del segundo trimestre en adelante queda pendiente para liquidarlo desde la pantalla de comisiones.
    print("Comisiones")
    if mes_actual > 3:
        desde, hasta = f"{anio}-01-01", f"{anio}-03-31"
        lv = llamar("POST", "/comisiones/liquidaciones", {"comercialId": vendedor, "desde": desde, "hasta": hasta,
                                                          "fecha": f"{anio}-04-05"})
        la = llamar("POST", "/comisiones/liquidaciones", {"comercialId": agente, "desde": desde, "hasta": hasta,
                                                          "fecha": f"{anio}-04-05", "registrarFacturaAgente": True,
                                                          "numeroFacturaAgente": f"AG-{anio}-03", "fechaFacturaAgente": f"{anio}-04-08"})
        paso(f"2 liquidaciones del 1.er trimestre: {lv['numero']} al vendedor ({lv['importe']:.2f} €) y "
             f"{la['numero']} al agente ({la['importe']:.2f} €, con su factura AG-{anio}-03 como gasto)")
    else:
        paso("omitidas (el primer trimestre aún no ha terminado)")

    # 9) Proveedores y acreedores: condiciones de compra (portes, Incoterm, plazo, pedido mínimo) y
    #    régimen de IVA, que deciden el IVA y la retención que se proponen en sus gastos y pedidos.
    print("Proveedores")
    proveedores = {}
    forma_proveedor = {"papeleria": "transferencia30", "muller": "confirming90", "asesora": "transferencia30",
                       "arrendador": "recibo30", "electrica": "recibo30", "agricultor": "pagare60", "distribuidora": "transferencia30"}
    for clave, datos in [
        ("papeleria", {"nombre": "Papelería Turia SL", "nifFiscal": "A11111119", "email": "pedidos@papeleriaturia.example", "iban": "ES79 2100 0813 6101 2345 6789",
                       "codigoIvaDefecto": "IVA21", "criterioCaja": True, "portes": "Pagados", "plazoEntregaDias": 2, "pedidoMinimo": 60,
                       "observacionesDocumentos": "Entregar en recepción, de 9:00 a 14:00.",
                       "calle": "Calle de Cuba 15", "codigoPostal": "46006", "poblacion": "Valencia", "provincia": "Valencia"}),
        ("muller", {"nombre": "Maschinenbau Müller GmbH", "nifIva": "DE123456789", "pais": "DE", "poblacion": "Stuttgart", "iban": "DE89 3704 0044 0532 0130 00",
                    "calle": "Industriestraße 40", "codigoPostal": "70565", "provincia": "Baden-Württemberg",
                    "regimenIva": "Intracomunitario", "incoterm": "FCA", "portes": "Debidos", "plazoEntregaDias": 21,
                    "observacionesDocumentos": "Indicar el nº de máquina en cada pedido de recambios."}),
        ("asesora", {"nombre": "Laura Gómez Asesora Fiscal", "nifFiscal": "22222222J", "esAcreedor": True, "tipo": "Profesional",
                     "tipoAcreedor": "Profesional", "porcentajeIrpfDefecto": 15, "claveRetencion": "G01",
                     "calle": "Gran Vía Marqués del Turia 49", "codigoPostal": "46005", "poblacion": "Valencia", "provincia": "Valencia"}),
        ("arrendador", {"nombre": "Inmuebles Ruzafa SL", "nifFiscal": "B46123451", "esAcreedor": True,
                        "tipoAcreedor": "Arrendador", "porcentajeIrpfDefecto": 19, "claveRetencion": "ARR",
                        "calle": "Calle de Sueca 30", "codigoPostal": "46006", "poblacion": "Valencia", "provincia": "Valencia"}),
        ("electrica", {"nombre": "Eléctrica del Turia SA", "nifFiscal": "A46111118", "esAcreedor": True,
                       "tipoAcreedor": "Suministros", "tipo": "Suministros",
                       "calle": "Avenida de Aragón 30", "codigoPostal": "46021", "poblacion": "Valencia", "provincia": "Valencia"}),
        ("agricultor", {"nombre": "Joaquín Pérez Lloret", "nifFiscal": "11111111H", "regimenIva": "Agricultura",
                        "porcentajeIrpfDefecto": 2, "claveRetencion": "H01"}),
        ("distribuidora", {"nombre": "Distribuciones Gráficas Albufera SL", "nifFiscal": "B46444444", "email": "comercial@graficasalbufera.example", "iban": "ES71 0030 2053 0912 3456 7895",
                           "codigoIvaDefecto": "IVA21", "portes": "Pagados", "plazoEntregaDias": 1,
                           "calle": "Camí de l'Alter 8", "codigoPostal": "46470", "poblacion": "Catarroja", "provincia": "Valencia"}),
    ]:
        alta = llamar("POST", "/proveedores", {**datos, "formaPagoDefectoId": formas[forma_proveedor[clave]]})
        proveedores[clave] = alta["id"]
        contacto = {
            "papeleria": {"telefono": "963 734 210", "emails": [{"email": "facturacion@papeleriaturia.example", "uso": "Facturas"}],
                          "comunicaciones": {"estado": "Acepta", "fecha": "2025-01-15", "origen": "Alta como proveedor"},
                          "contactos": [{"nombre": "Rosa Climent", "cargo": "Atención a empresas", "telefono": "963 734 212",
                                         "email": "rosa.climent@papeleriaturia.example", "principal": True}]},
            "muller": {"telefono": "+49 711 400 200", "web": "www.mueller-maschinenbau.example",
                       "contactos": [{"nombre": "Klaus Becker", "cargo": "Export Sales", "email": "k.becker@mueller-maschinenbau.example", "principal": True}]},
            "asesora": {"telefono": "963 410 220", "movil": "622 310 410"},
            "electrica": {"telefono": "900 100 200", "web": "www.electricaturia.example"},
        }.get(clave)
        if contacto and alta.get("sujetoId"):
            llamar("PUT", f"/sujetos/{alta['sujetoId']}/contactabilidad", contacto)
    paso("7 proveedores y acreedores: criterio de caja con pedido mínimo, intracomunitario (INTRA), agricultor en REAGP, "
         "asesora (profesional, IRPF 15 %), arrendador (19 % al 115) y suministros; cada uno con su forma de pago")
    # Regla de contabilización por tipo: lo que se compra a proveedores de Suministros va a la 628.
    llamar("POST", "/contabilidad/reglas", {"sentido": "Compra", "tipoTercero": "Suministros", "cuentaCodigo": "628"})
    paso("1 regla de contabilización por tipo: las compras a Suministros van a la 628")

    # 9b) Agricultores y socios: régimen de IVA (REAGP con compensación o general), retención con clave H y la ficha de
    #     proveedor con la que se le compra, cuya parte fiscal se lleva desde el agricultor.
    print("Agricultores")
    joaquin = llamar("POST", "/agricultores", {
        "nombre": "Joaquín Pérez Lloret", "nombreComercial": "Huerta Pérez", "nifFiscal": "11111111H", "calle": "Camí de la Mar, 4",
        "codigoPostal": "46470", "poblacion": "Catarroja", "provincia": "Valencia", "esSocio": True, "numeroSocio": "007",
        "fechaAlta": "2019-03-01", "regimen": "Reagp", "codigoImpuesto": "REAGP12", "porcentajeIrpfDefecto": 2, "claveRetencion": "H01",
        "iban": "ES06 3159 0011 1323 4567 8901"})
    llamar("POST", f"/agricultores/{joaquin['id']}/proveedor", {})  # su NIF ya tiene ficha de proveedor: se le compra con ella
    sat = llamar("POST", "/agricultores", {
        "nombre": "SAT Hortícola del Turia", "nifFiscal": "V46123451", "calle": "Carretera de Silla, km 3", "codigoPostal": "46460",
        "poblacion": "Silla", "provincia": "Valencia", "esSocio": True, "numeroSocio": "012", "fechaAlta": f"{anio - 3}-01-15",
        "regimen": "General", "codigoImpuesto": "IVA4", "autofacturacionDesde": f"{anio}-01-01",
        "observaciones": "Acuerdo de autofacturación firmado en la asamblea de diciembre."})
    proveedores["sat"] = llamar("POST", f"/agricultores/{sat['id']}/proveedor", {})["proveedorId"]  # se le crea su ficha de proveedor
    llamar("POST", "/agricultores", {
        "nombre": "Vicent Sorts Ferrer", "nombreComercial": "Granja Les Sorts", "nifFiscal": "33333333P", "calle": "Partida Les Sorts, 18",
        "codigoPostal": "46200", "poblacion": "Paiporta", "provincia": "Valencia", "regimen": "Reagp", "codigoImpuesto": "REAGP105",
        "porcentajeIrpfDefecto": 1, "claveRetencion": "H02", "observaciones": "Engorde de porcino: retención del 1 %."})
    paso("3 agricultores: socio en el REAGP al que se le compra con su ficha de proveedor, SAT socia en régimen general con "
         "autofacturación (se le crea su ficha de proveedor) y ganadero en el REAGP al 10,5 % con retención H02")

    # El papel se le compra a la papelería, y hay un pedido en curso: 4 cajas al precio y con la referencia de sus condiciones. Lleva
    # también libros, que no le hemos comprado nunca, al 4 %: al facturarlo se propone un gasto por cada tipo de IVA.
    llamar("PUT", f"/productos/{papel}", {"proveedorHabitualId": proveedores["papeleria"]})
    # Lo venden dos: la papelería por cajas, más barata desde 20 y con la subida del año que viene ya anunciada, y la distribuidora
    # por palés, algo más cara pero de un día para otro, que lo factura por cada 100 paquetes. Los libros, con descuento sobre el PVP.
    llamar("PUT", f"/productos/{papel}/proveedores", {"proveedores": [
        {"proveedorId": proveedores["papeleria"], "referenciaProveedor": "PT-80A4", "descripcionProveedor": "Papel multifunción A4 80 g, 500 hojas", "unidadPedido": "caja",
         "cantidadMinima": 2, "plazoEntregaDias": 2, "unidadPrecio": "caja", "observaciones": "Los pedidos de antes de las 12:00 salen el mismo día.", "precios": [
             {"desde": f"{anio - 1}-01-01", "precio": 14.9}, {"desde": f"{anio}-01-01", "precio": 15.5}, {"desde": f"{anio}-01-01", "cantidadDesde": 20, "precio": 15.5, "descuento": 4},
             {"desde": f"{anio + 1}-01-01", "precio": 16.1}, {"desde": f"{anio + 1}-01-01", "cantidadDesde": 20, "precio": 16.1, "descuento": 4}]},
        {"proveedorId": proveedores["distribuidora"], "referenciaProveedor": "80-A4-P", "unidadPedido": "palé", "cantidadMinima": 1, "plazoEntregaDias": 1, "unidadPrecio": "paquete",
         "precioPor": 100, "precios": [{"desde": f"{anio}-01-01", "precio": 315}]}]})
    llamar("PUT", f"/productos/{productos['LIBRO']}/proveedores", {"proveedores": [
        {"proveedorId": proveedores["distribuidora"], "referenciaProveedor": "9788412345674", "multiplo": 5, "plazoEntregaDias": 3,
         "precios": [{"desde": f"{anio}-01-01", "precio": 24, "descuento": 40, "descuento2": 5, "pvpRecomendado": 24}]}]})
    paso("Condiciones de compra: el papel de dos proveedores, con precio por caja, tramos, subida anunciada y precio por 100 paquetes, y los libros con descuento sobre el PVP")
    llamar("POST", "/compras/pedidos", {"proveedorId": proveedores["papeleria"], "lineas": [
        {"productoId": papel, "descripcion": "Papel A4 80 g", "cantidad": 4},
        {"productoId": productos["LIBRO"], "descripcion": "Libro técnico", "cantidad": 10, "precioUnitario": 13.2}]})
    paso("1 pedido de compra de papel en cajas y libros, con dos tipos de IVA")
    # Dos almacenes con sus ubicaciones. Lo que llega sin decir dónde va a la de su familia o a la suya: los libros a su estantería
    # y al mostrador de la tienda, el papel a la suya salvo el de la distribuidora, que viene en palés y se queda en el suelo.
    general = llamar("GET", "/inventario/almacenes")[0]["id"]
    llamar("PUT", f"/inventario/almacenes/{general}", {"direccion": {"calle": "Polígono La Red, parcela 14", "codigoPostal": "46470", "poblacion": "Catarroja", "provincia": "Valencia", "pais": "ES"},
                                                       "responsable": "Encargado de almacén", "telefono": "961 220 340", "horario": "De 7:00 a 15:00"})
    tienda = llamar("POST", "/inventario/almacenes", {"codigo": "TIENDA", "nombre": "Tienda", "horario": "De 10:00 a 14:00"})["id"]
    llamar("POST", "/inventario/almacenes", {"codigo": "FURGO", "nombre": "Furgoneta de reparto", "tipo": "Movil", "matricula": "4821 KLM"})
    sitios = {}
    for almacen, codigo, nombre in [(general, "A-01", "Estantería de libros"), (general, "A-02", "Papel y envases"), (general, "B-01", "Bebidas"), (general, "SUELO", "Palés"),
                                    (tienda, "MOSTRADOR", "Mostrador"), (tienda, "NEVERA", "Nevera")]:
        sitios[codigo] = {"almacenId": almacen, "ubicacionId": llamar("POST", "/inventario/ubicaciones", {"almacenId": almacen, "codigo": codigo, "nombre": nombre})["id"]}
    # Dos pasillos de preparación de una vez, y un sitio para lo que hay que revisar: lo que se deja allí no se sirve.
    llamar("POST", f"/inventario/almacenes/{general}/ubicaciones/serie", {"patron": {"pasillos": "C-D", "estanterias": "01-04", "alturas": "1-3", "separador": "-"},
        "comunes": {"tipo": "Picking", "cargaMaximaKg": 1200, "capacidadPales": 2, "volumenM3": 4.5}, "ordenDesde": 10, "previsualizar": False})
    llamar("POST", "/inventario/ubicaciones", {"almacenId": general, "codigo": "CUARENTENA", "nombre": "Pendiente de revisar", "tipo": "Cuarentena"})
    llamar("PUT", f"/inventario/ubicaciones-defecto/familias/{familias['libros']}", {"reglas": [sitios["A-01"], sitios["MOSTRADOR"]]})
    llamar("PUT", f"/inventario/ubicaciones-defecto/productos/{papel}", {"reglas": [sitios["A-02"], {**sitios["SUELO"], "proveedorId": proveedores["distribuidora"]}]})
    # Lo que ya había estaba sin colocar: se pasa a su sitio.
    for articulo, codigo in [(productos["LIBRO"], "A-01"), (papel, "A-02")]:
        for e in llamar("GET", f"/inventario/stock/producto/{articulo}"):
            if e["cantidad"] > 0:
                llamar("POST", "/inventario/traspaso", {"productoId": articulo, "almacenOrigenId": general, "almacenDestinoId": general, "cantidad": e["cantidad"],
                                                        "ubicacionDestinoId": sitios[codigo]["ubicacionId"], "motivo": "Colocar en su estantería"})
    paso("Almacén general, tienda y furgoneta, con sus ubicaciones y dónde se guardan los libros y el papel")
    # Otro a la distribuidora, ya recibido: 5 libros con el 42+5 pactado por teléfono en vez del 40+5. Al recibirlo queda como su precio.
    libros = llamar("POST", "/compras/pedidos", {"proveedorId": proveedores["distribuidora"], "fecha": f"{anio}-{mes_actual:02d}-01", "lineas": [
        {"productoId": productos["LIBRO"], "descripcion": "Libro técnico", "cantidad": 5, "precioUnitario": 24, "descuento": 42, "descuento2": 5}]})
    llamar("POST", f"/compras/pedidos/{libros['id']}/confirmar")
    llamar("POST", f"/compras/pedidos/{libros['id']}/recibir", {"referencia": "ALB-20931", "almacenId": general, "lineas": [{"lineaPedidoId": libros["lineas"][0]["id"], "cantidad": 5}]})
    paso("1 pedido de libros recibido con un descuento mejor que el de la tarifa, que queda como precio de la distribuidora")
    # Un artículo por lotes: 180 días de vida útil y no se sirve con menos de 30. Un pedido suyo llega en dos lotes: el que caduca
    # antes ya no tiene vida para servirse y sale en Caducidades; el otro, sin fecha en el albarán, toma la de su vida útil.
    zumo = llamar("POST", "/productos", {"nombre": "Zumo de naranja 1 l", "referencia": "ZUMO-1L", "clase": "Mercaderia", "unidad": "botella", "precioUnitario": 2.4, "precioCompra": 1.35,
                                         "codigoIva": "IVA10", "controlarStock": True, "seguimiento": "Lote", "vidaUtilDias": 180, "diasMinimosVida": 30,
                                         "proveedorHabitualId": proveedores["distribuidora"], "codigoIntrastat": "20091200", "paisOrigen": "ES", "pesoNeto": 1.04})["id"]
    llamar("PUT", f"/inventario/ubicaciones-defecto/productos/{zumo}", {"reglas": [sitios["B-01"], sitios["NEVERA"]]})
    zumos = llamar("POST", "/compras/pedidos", {"proveedorId": proveedores["distribuidora"], "lineas": [
        {"productoId": zumo, "descripcion": "Zumo de naranja 1 l", "cantidad": 120, "precioUnitario": 1.35}]})
    llamar("POST", f"/compras/pedidos/{zumos['id']}/confirmar")
    llamar("POST", f"/compras/pedidos/{zumos['id']}/recibir", {"referencia": "ALB-21107", "almacenId": general, "lineas": [
        {"lineaPedidoId": zumos["lineas"][0]["id"], "cantidad": 120, "lotes": [
            {"codigo": "ZN-0412", "cantidad": 24, "caducidad": (HOY + timedelta(days=21)).isoformat(), "loteProveedor": "L-88120"},
            {"codigo": "ZN-0533", "cantidad": 96, "loteProveedor": "L-88954"}]}]})
    # Cuánto debe haber en cada sitio: el zumo de la tienda se trae del general por cajas de 6, más en verano; en el general se compra.
    llamar("PUT", f"/inventario/niveles-stock/productos/{zumo}", {"niveles": [
        {"almacenId": general, "minimo": 60, "maximo": 240, "multiplo": 6, "plazoEntregaDias": 3},
        {"almacenId": tienda, "minimo": 18, "maximo": 48, "multiplo": 6, "reponer": "Traspaso", "almacenOrigenId": general},
        {"almacenId": tienda, "desdeMes": 6, "hastaMes": 9, "minimo": 48, "maximo": 120, "multiplo": 6, "reponer": "Traspaso", "almacenOrigenId": general}]})
    # La tienda se surte del almacén general: del zumo sale el lote que antes caduca y va a la nevera; los libros, al mostrador.
    for articulo, cantidad in [(zumo, 30), (productos["LIBRO"], 8)]:
        llamar("POST", "/inventario/traspaso", {"productoId": articulo, "almacenOrigenId": general, "almacenDestinoId": tienda, "cantidad": cantidad, "repartir": True, "motivo": "Reponer la tienda"})
    paso("Zumo por lotes, con vida útil y días mínimos al servir, un pedido recibido en dos lotes, la tienda surtida del almacén general y sus niveles de stock por almacén y temporada")

    # 10) Gastos repartidos por el año. Los de la oficina van a su centro de coste. Los de un proveedor de ficha no indican IVA ni retención: los toman de su ficha.
    #     Al agricultor del REAGP la empresa le expide el recibo de compensación (serie RC) y a la SAT, con acuerdo de
    #     autofacturación, su factura (serie AF): ni uno ni otro llevan nº de factura del proveedor.
    print("Gastos")
    gastos = [
        (1, "Alquiler oficina enero", 400, None, "arrendador"),
        (2, "Suministros", 120, None, "electrica"),
        (3, "Software (suscripciones)", 90, "IVA21", None),
        (3, "Recambios de la envasadora", 850, None, "muller"),
        (4, "Alquiler oficina abril", 400, None, "arrendador"),
        (4, "Naranja para zumo (campaña)", 1200, None, "agricultor"),
        (5, "Material de oficina", 65, None, "papeleria"),
        (5, "Tomate de industria (campaña)", 2400, None, "sat"),
        (6, "Asesoría trimestral", 180, None, "asesora"),
        (7, "Publicidad online", 250, "IVA21", None),
        (8, "Formación externa", 300, "IVA21", None),
    ]
    n_gastos = 0
    expedidos = {}
    for mes, concepto, base, iva, proveedor in gastos:
        if mes > mes_actual:
            continue
        cuerpo = {"concepto": concepto, "baseImponible": base, "fecha": f"{anio}-{mes:02d}-05"}
        if iva:
            cuerpo["codigoIva"] = iva
        if proveedor in ("arrendador", "electrica", "papeleria", "asesora"):
            cuerpo["centroCosteId"] = centros["ADM"]
        if proveedor:
            cuerpo["proveedorId"] = proveedores[proveedor]
            if proveedor == "agricultor":
                cuerpo["lugarOperacion"] = "Almacén de la cooperativa, Catarroja"
            elif proveedor != "sat":
                cuerpo["numeroFacturaProveedor"] = f"{mes:02d}-{n_gastos + 1:03d}"
        gasto = llamar("POST", "/gastos", cuerpo)
        if proveedor in ("agricultor", "sat"):
            expedidos[proveedor] = gasto
        n_gastos += 1
    paso(f"{n_gastos} gastos (de proveedores y acreedores de ficha, con su IVA: IVA21, INTRA, REAGP12, IVA4 y su retención: 15 %, 19 % ARR, 2 %)")
    if "agricultor" in expedidos:
        recibo = expedidos["agricultor"]
        llamar("POST", f"/gastos/{recibo['id']}/firma", {"fecha": f"{anio}-04-07"})
        paso(f"Recibo de compensación {recibo['numeroFacturaProveedor']} a Joaquín Pérez (REAGP 12 %), firmado por él")
    if "sat" in expedidos:
        paso(f"Autofactura {expedidos['sat']['numeroFacturaProveedor']} de la SAT Hortícola del Turia (IVA 4 %), pendiente de su conformidad")

    # 10b) Un presupuesto con los precios del cliente: no los lleva escritos, salen de los suyos (papel a precio cerrado y libros
    #      con el descuento de su tarifa y el especial).
    print("Presupuestos")
    presupuesto = llamar("POST", "/presupuestos", {"clienteId": clientes[2], "diasValidez": 30, "lineas": [
        {"productoId": papel, "cantidad": 100}, {"productoId": productos["LIBRO"], "cantidad": 6}, {"productoId": pack, "cantidad": 3}]})
    paso(f"presupuesto {presupuesto['numeroCompleto']} a Talleres Ebro, con sus precios")
    oferta = llamar("POST", "/presupuestos", {"clienteId": clientes[3], "diasValidez": 30, "lineas": [{"productoId": productos["TARRINA"], "cantidad": 5000}, {"productoId": film, "cantidad": 2}]})
    paso(f"presupuesto {oferta['numeroCompleto']} a Bar La Plaza: avisa del impuesto del plástico que se añadirá en la factura")
    # Pedidos de compra: uno que debía haber llegado, repartido entre el almacén y la tienda, con sus portes y sus palés; otro en dólares a un proveedor de
    # Estados Unidos, enviado y cambiado después, con el flete que factura el transitario; y otro servido en parte, con lo que no va a llegar cerrado.
    # Los portes de la papelería se añaden solos a sus pedidos, y la descarga con grúa está guardada para elegirla.
    # Antes, las compras de papel y de libros de los dos últimos años, ya pagadas: con ellas se ve cómo han cambiado los precios.
    print("Compras anteriores")
    anteriores = [
        (anio - 1, 2, 12, "papeleria", papel, 30, 12.9), (anio - 1, 5, 21, "papeleria", papel, 40, 13.1), (anio - 1, 6, 10, "distribuidora", productos["LIBRO"], 24, 11.8),
        (anio - 1, 10, 3, "papeleria", papel, 45, 13.45), (anio - 1, 11, 18, "distribuidora", productos["LIBRO"], 12, 12.1), (anio, 1, 22, "papeleria", papel, 36, 13.6),
        (anio, 4, 8, "distribuidora", productos["LIBRO"], 30, 12.4), (anio, 6, 17, "papeleria", papel, 50, 13.95), (anio, 9, 24, "distribuidora", productos["LIBRO"], 18, 12.75)]
    anteriores = [c for c in anteriores if date(*c[:3]) < HOY - timedelta(days=40)]
    for n, (de, mes, dia, quien, producto, cuantos, precio) in enumerate(anteriores, 1):
        el_dia = date(de, mes, dia)
        compra = llamar("POST", "/compras/facturas", {"proveedorId": proveedores[quien], "numeroFacturaProveedor": f"{de % 100}-{1180 + n * 37}", "fechaFactura": el_dia.isoformat(), "fecha": el_dia.isoformat(),
                                                      "concepto": "Reposición de almacén", "lineas": [{"productoId": producto, "cantidad": cuantos, "unidad": "caja" if producto == papel else None, "precioUnitario": precio}]})
        llamar("POST", "/pagos", {"gastoId": compra["id"], "importe": compra["total"], "fecha": (el_dia + timedelta(days=30)).isoformat(), "metodo": "Transferencia"})
    paso(f"{len(anteriores)} facturas de papel y de libros anteriores, pagadas")
    print("Pedidos de compra")
    llamar("POST", "/parametros/conceptos-compra", {"concepto": "Portes", "valor": 18, "destino": "Aparte", "cuenta": "624", "enCoste": True, "orden": 10, "ambito": "Proveedor", "proveedorDestinoId": proveedores["papeleria"], "conceptoEnIdiomas": {"en": "Shipping"}})
    llamar("POST", "/parametros/conceptos-compra", {"concepto": "Descarga con grúa", "valor": 85, "destino": "Aparte", "enCoste": True, "orden": 20, "ambito": "AMano"})
    def pedir(datos, via=None, a=None):
        p = llamar("POST", "/compras/pedidos", {"confirmar": True, **datos})
        if via:
            llamar("POST", f"/compras/pedidos/{p['id']}/marcar-enviado", {"via": via, "destinatario": a})
        return p
    en_tienda = pedir({"proveedorId": proveedores["papeleria"], "fecha": (HOY - timedelta(days=9)).isoformat(), "fechaPrevista": (HOY - timedelta(days=2)).isoformat(), "almacenId": general,
                       "referencia": "PRES-0448", "atencionDe": "Rosa Climent", "lineas": [{"productoId": papel, "cantidad": 20}, {"productoId": papel, "cantidad": 3, "almacenId": tienda}], "conceptos": [
                           {"concepto": "Palés retornables", "valor": 7.5, "linea": 1}, {"concepto": "Portes", "valor": 18, "cuenta": "624", "enCoste": True}, {"concepto": "Descuento de campaña", "valor": 3, "calculo": "Porcentaje", "esAbono": True, "destino": "EnElPrecio"}]},
                      "Email", "pedidos@papeleriaturia.example")
    boston = llamar("POST", "/proveedores", {"nombre": "Boston Packaging Inc", "nifFiscal": "04-3218899", "pais": "US", "poblacion": "Boston", "provincia": "Massachusetts", "calle": "88 Harbor Street", "codigoPostal": "02110",
                                             "divisa": "USD", "idioma": "en", "regimenIva": "Importacion", "incoterm": "FOB", "plazoEntregaDias": 30})["id"]
    transitario = llamar("POST", "/proveedores", {"nombre": "Transitarios del Puerto SL", "nifFiscal": "B46331203", "poblacion": "València", "provincia": "Valencia", "calle": "Avenida del Puerto 210", "codigoPostal": "46023"})["id"]
    en_dolares = pedir({"proveedorId": boston, "referencia": "Q-3381", "notasInternas": "Recogerá el transitario en Boston.", "lineas": [
        {"descripcion": "Precintadora semiautomática CS-50", "cantidad": 2, "precioUnitario": 1480}, {"descripcion": "Rodillo de recambio", "cantidad": 12, "precioUnitario": 38.5, "descuento": 5},
        {"productoId": film, "cantidad": 60, "precioUnitario": 5.1}],
        "conceptos": [{"concepto": "Embalaje de exportación", "valor": 65, "enCoste": True}, {"concepto": "Flete marítimo", "valor": 420, "destino": "SoloCoste", "acreedorId": transitario}]}, "Web", "orders.bostonpackaging.example")
    llamar("PUT", f"/compras/pedidos/{en_dolares['id']}", {**{c: en_dolares[c] for c in ("referencia", "notasInternas", "incoterm", "compradorId", "almacenId")}, "fechaPrevista": (HOY + timedelta(days=45)).isoformat()})
    estantes = pedir({"proveedorTexto": "Metálicas del Júcar", "fecha": (HOY - timedelta(days=5)).isoformat(), "lineas": [{"descripcion": "Estantería metálica 200 × 100 × 40", "cantidad": 10, "precioUnitario": 64, "codigoIva": "IVA21"}]}, "Telefono", "Ramón")
    llamar("POST", f"/compras/pedidos/{estantes['id']}/recibir", {"referencia": "A-1190", "lineas": [{"lineaPedidoId": estantes["lineas"][0]["id"], "cantidad": 8}]})
    llamar("POST", f"/compras/pedidos/{estantes['id']}/cerrar-pendiente", {"motivo": "Modelo descatalogado"})
    paso(f"{en_tienda['numeroCompleto']} de papel con entrega vencida, {en_dolares['numeroCompleto']} en dólares y {estantes['numeroCompleto']} servido en parte, con el resto cerrado")
    # Dos pedidos a la distribuidora que llegan en un solo albarán, con su transporte, un lote para cada fecha y un expositor sin cargo; y una compra de mostrador, sin
    # pedido, en la que falta por saber un precio.
    para_general = pedir({"proveedorId": proveedores["distribuidora"], "fecha": (HOY - timedelta(days=6)).isoformat(), "referencia": "W-5512", "almacenId": general, "lineas": [
        {"productoId": zumo, "cantidad": 60}, {"productoId": productos["LIBRO"], "cantidad": 6}]})
    para_tienda = pedir({"proveedorId": proveedores["distribuidora"], "fecha": (HOY - timedelta(days=3)).isoformat(), "almacenId": tienda, "lineas": [{"productoId": productos["LIBRO"], "cantidad": 4}]})
    juntos = llamar("POST", "/compras/albaranes", {"proveedorId": proveedores["distribuidora"], "fecha": (HOY - timedelta(days=1)).isoformat(), "referencia": "ALB-21644", "matricula": "4821 LKM", "conductor": "Andrés Pla",
        "fechaSalida": (HOY - timedelta(days=1)).isoformat(), "fechaLlegada": (HOY - timedelta(days=1)).isoformat(), "bultos": 7, "pesoKg": 74.5, "observaciones": "Una caja de libros abierta, sin faltas.", "lineas": [
            {"lineaPedidoId": para_general["lineas"][0]["id"], "cantidad": 60, "lotes": [
                {"codigo": "ZN-0611", "cantidad": 36, "caducidad": (HOY + timedelta(days=150)).isoformat()}, {"codigo": "ZN-0612", "cantidad": 24, "caducidad": (HOY + timedelta(days=172)).isoformat()}]},
            {"lineaPedidoId": para_general["lineas"][1]["id"], "cantidad": 5}, {"lineaPedidoId": para_tienda["lineas"][0]["id"], "cantidad": 4},
            {"descripcion": "Expositor de cartón", "cantidad": 1, "precioUnitario": 0, "codigoIva": "IVA21"}],
        "conceptos": [{"concepto": "Portes", "valor": 12.5, "cuenta": "624", "enCoste": True}]})
    directo = llamar("POST", "/compras/albaranes", {"proveedorId": proveedores["papeleria"], "fecha": (HOY - timedelta(days=2)).isoformat(), "referencia": "TK-0092", "almacenId": tienda, "lineas": [
        {"productoId": papel, "cantidad": 5}, {"descripcion": "Archivadores de palanca", "cantidad": 12, "sinPrecio": True, "codigoIva": "IVA21"}]})
    paso(f"albarán {juntos['numeroCompleto']} con lo de dos pedidos de la distribuidora y {directo['numeroCompleto']} de la papelería, sin pedido y con un precio pendiente")
    # Facturas de compra: dos albaranes de la papelería en una sola, con el papel más caro que en ellos y sus portes, dos vencimientos y el original adjunto; y la del taller,
    # con una parte del IVA no deducible y la tasa que pagó por la empresa.
    entregas = [llamar("POST", "/compras/albaranes", {"proveedorId": proveedores["papeleria"], "fecha": (HOY - timedelta(days=dias)).isoformat(), "referencia": referencia, "almacenId": general,
                                                      "lineas": [{"productoId": papel, "cantidad": cantidad}]}) for dias, referencia, cantidad in ((17, "A-6613", 20), (11, "A-6640", 15))]
    propuestas = llamar("POST", "/compras/facturas/lineas", {"albaranes": [a["id"] for a in entregas]})["lineas"]
    lineas = [{**{c: l[c] for c in ("lineaAlbaranId", "conceptoId", "productoId", "descripcion", "cantidad", "unidad", "codigoIva", "descuento", "descuento2", "cuenta")},
               "precioUnitario": round(l["precioUnitario"] + (0.1 if l["productoId"] else 0), 4)} for l in propuestas]
    factura = {"proveedorId": proveedores["papeleria"], "numeroFacturaProveedor": "2214/26", "fechaFactura": (HOY - timedelta(days=9)).isoformat(), "fecha": (HOY - timedelta(days=8)).isoformat(),
               "lineas": lineas}
    total = llamar("POST", "/compras/facturas/calcular", {"factura": factura})["factura"]["total"]
    mitad = round(total / 2, 2)
    de_papel = llamar("POST", "/compras/facturas", {**factura, "totalFactura": total, "vencimientos": [
        {"fecha": (HOY + timedelta(days=21)).isoformat(), "importe": mitad}, {"fecha": (HOY + timedelta(days=51)).isoformat(), "importe": round(total - mitad, 2)}]})
    llamar("POST", f"/compras/facturas/{de_papel['id']}/adjuntos", {"nombre": "Factura 2214-26.pdf", "contenido": (
        "JVBERi0xLjQKMSAwIG9iago8PC9UeXBlL0NhdGFsb2cvUGFnZXMgMiAwIFI+PgplbmRvYmoKMiAwIG9iago8PC9UeXBlL1BhZ2VzL0tpZHNbMyAwIFJdL0NvdW50IDE+PgplbmRvYmoKMyAwIG9iag"
        "o8PC9UeXBlL1BhZ2UvUGFyZW50IDIgMCBSL01lZGlhQm94WzAgMCA1OTUgODQyXS9Db250ZW50cyA0IDAgUi9SZXNvdXJjZXM8PC9Gb250PDwvRjEgNSAwIFI+Pj4+Pj4KZW5kb2JqCjQgMCBvYmoK"
        "PDwvTGVuZ3RoIDE1MD4+c3RyZWFtCkJUIC9GMSAxMiBUZiA3MiA3NjAgVGQgMTggVEwgKFBhcGVsZXJpYSBUdXJpYSBTTCkgVGogVCogKEZhY3R1cmEgMjIxNC8yNikgVGogVCogKEFsYmFyYW5lcy"
        "BBLTY2MTMgeSBBLTY2NDApIFRqIFQqIChEb2N1bWVudG8gZGUgZGVtb3N0cmFjaW9uKSBUaiBUKiBFVAplbmRzdHJlYW0KZW5kb2JqCjUgMCBvYmoKPDwvVHlwZS9Gb250L1N1YnR5cGUvVHlwZTEv"
        "QmFzZUZvbnQvSGVsdmV0aWNhPj4KZW5kb2JqCnhyZWYKMCA2CjAwMDAwMDAwMDAgNjU1MzUgZiAKMDAwMDAwMDAwOSAwMDAwMCBuIAowMDAwMDAwMDU0IDAwMDAwIG4gCjAwMDAwMDAxMDUgMDAwMD"
        "AgbiAKMDAwMDAwMDIxNyAwMDAwMCBuIAowMDAwMDAwNDE1IDAwMDAwIG4gCnRyYWlsZXIKPDwvU2l6ZSA2L1Jvb3QgMSAwIFI+PgpzdGFydHhyZWYKNDc4CiUlRU9GCg==")})
    del_taller = llamar("POST", "/compras/facturas", {"proveedorTexto": "Talleres Huerta Sur SL", "proveedorNif": "B46204178", "numeroFacturaProveedor": "T-0381", "fechaFactura": (HOY - timedelta(days=4)).isoformat(),
        "concepto": "Revisión e ITV de la furgoneta", "centroCosteId": centros["ADM"], "lineas": [
            {"descripcion": "Revisión y cambio de aceite", "cantidad": 1, "precioUnitario": 186.4, "codigoIva": "IVA21", "porcentajeDeducible": 50, "cuenta": "622"},
            {"descripcion": "Tasa de la ITV", "cantidad": 1, "precioUnitario": 41.3, "suplido": True}]})
    paso(f"facturas de compra {de_papel['numeroCompleto']}, de dos albaranes y a dos vencimientos, con su original, y {del_taller['numeroCompleto']}, con IVA deducible al 50 % y un suplido")
    # La descarga con plataforma que no estaba prevista se reparte entre los tres albaranes y sube el coste de su mercancía.
    descarga = llamar("POST", "/compras/facturas", {"proveedorId": acreedor_tba, "numeroFacturaProveedor": "TBA-2198", "fechaFactura": (HOY - timedelta(days=3)).isoformat(), "concepto": "Descarga con plataforma", "lineas": [
        {"descripcion": "Descarga con plataforma elevadora", "cantidad": 1, "precioUnitario": 48, "codigoIva": "IVA21", "cuenta": "624", "imputa": {"reparto": "PorImporte", "albaranes": [juntos["id"], *(a["id"] for a in entregas)]}}]})
    paso(f"factura {descarga['numeroCompleto']} de la descarga, imputada al coste de {len(descarga['lineas'][0]['imputa']['albaranes'])} albaranes")
    # Rectificativas de los proveedores: la papelería abona lo que cobró de más por el papel, que se descuenta de su factura; la descarga ya se había pagado cuando la rebajan, y
    # queda dinero a favor de la empresa.
    abono_papel = llamar("POST", "/compras/facturas", {"numeroFacturaProveedor": "R-31/26", "fechaFactura": (HOY - timedelta(days=5)).isoformat(), "fecha": (HOY - timedelta(days=5)).isoformat(),
        "concepto": "Diferencia de precio del papel", "rectifica": {"metodo": "Diferencias", "causa": "DiferenciaPrecio", "facturas": [{"facturaId": de_papel["id"]}]},
        "lineas": [{"rectificaLineaId": l["id"], "cantidad": l["cantidad"], "precioUnitario": -0.1} for l in de_papel["lineas"] if l["productoId"]]})
    llamar("POST", "/pagos", {"gastoId": descarga["id"], "importe": descarga["total"], "fecha": (HOY - timedelta(days=2)).isoformat(), "metodo": "Transferencia"})
    abono_descarga = llamar("POST", "/compras/facturas", {"numeroFacturaProveedor": "TBA-R-014", "fechaFactura": (HOY - timedelta(days=1)).isoformat(), "concepto": "Bonificación de la descarga",
        "rectifica": {"metodo": "Diferencias", "causa": "DescuentoPosterior", "explicacion": "Espera en el muelle", "facturas": [{"facturaId": descarga["id"]}]},
        "lineas": [{"rectificaLineaId": descarga["lineas"][0]["id"], "cantidad": 1, "precioUnitario": -12}]})
    paso(f"rectificativas de compra {abono_papel['numeroCompleto']}, descontada de la factura del papel, y {abono_descarga['numeroCompleto']}, con {-abono_descarga['total']:.2f} € a favor de la empresa")
    # Devoluciones a proveedores: unas cajas de papel mojadas, ya abonadas; otras de otro albarán, pendientes de abono; unos zumos que aún no se habían facturado, y dos libros de los que el
    # proveedor ha repuesto uno.
    def devolver(albaran, linea, cantidad, dias, causa, **mas):
        suya = albaran["lineas"][linea]
        lotes = [{"codigo": suya["lotes"][0]["codigo"], "cantidad": cantidad}] if suya["lotes"] else None
        return llamar("POST", "/compras/devoluciones", {"fecha": (HOY - timedelta(days=dias)).isoformat(), "causa": causa, "lineas": [{"lineaAlbaranId": suya["id"], "cantidad": cantidad, "lotes": lotes}], "enviar": True, **mas})
    mojadas = devolver(entregas[0], 0, 3, 6, "Deteriorada", autorizacion="RMA-2198", explicacion="Embalaje abierto y papel húmedo")
    por_abonar = llamar("GET", f"/compras/devoluciones/{mojadas['id']}/abono")["lineas"][0]
    abono_mojadas = llamar("POST", "/compras/facturas", {"numeroFacturaProveedor": "R-37/26", "fechaFactura": (HOY - timedelta(days=4)).isoformat(), "fecha": (HOY - timedelta(days=3)).isoformat(), "concepto": "Abono del papel devuelto",
        "rectifica": {"metodo": "Diferencias", "causa": "DevolucionMercancia", "facturas": [{"facturaId": por_abonar["facturaId"]}]},
        "lineas": [{"rectificaLineaId": por_abonar["lineaFacturaId"], "lineaDevolucionId": por_abonar["lineaDevolucionId"], "cantidad": -por_abonar["cantidad"],
                    **{campo: por_abonar[campo] for campo in ("precioUnitario", "descuento", "descuento2")}}]})
    atascan = devolver(entregas[1], 0, 2, 2, "Calidad", autorizacion="RMA-2231", explicacion="Se atasca en la impresora")
    zumos_devueltos = devolver(juntos, 0, 12, 0, "Caducada")
    libros_mal = devolver(juntos, 1, 2, 0, "Defectuosa", compensacion="Reposicion", autorizacion="DEV-118", explicacion="Encuadernación suelta")
    repuesto = llamar("POST", f"/compras/devoluciones/{libros_mal['id']}/reposicion", {"referencia": "ALB-21702", "lineas": [{"lineaId": libros_mal["lineas"][0]["id"], "cantidad": 1}]})
    paso(f"devoluciones a proveedores {mojadas['numeroCompleto']}, abonada con {abono_mojadas['numeroCompleto']}, {atascan['numeroCompleto']}, pendiente de abono, {zumos_devueltos['numeroCompleto']}, sin facturar, "
         f"y {libros_mal['numeroCompleto']}, repuesta en parte con {repuesto['numeroCompleto']}")
    # La puesta en marcha que facturan los americanos en dólares: se paga en ellos y sale algo menos de lo que valía al registrarla.
    puesta_en_marcha = llamar("POST", "/compras/facturas", {"proveedorId": boston, "numeroFacturaProveedor": "BP-10442", "fechaFactura": (HOY - timedelta(days=15)).isoformat(), "fecha": (HOY - timedelta(days=14)).isoformat(),
        "concepto": "Puesta en marcha a distancia", "lineas": [{"descripcion": "Asistencia para la puesta en marcha de la precintadora", "cantidad": 4, "precioUnitario": 95, "codigoIva": "ISP", "cuenta": "623"}]})
    pagada = llamar("POST", "/pagos", {"gastoId": puesta_en_marcha["id"], "importe": round(puesta_en_marcha["total"] - 3.12, 2), "importeDivisa": 380, "metodo": "Transferencia"})["movimientos"][0]
    paso(f"factura {puesta_en_marcha['numeroCompleto']} de Boston Packaging, de 380 USD, pagada con {-pagada['diferenciaCambio']:.2f} € de diferencia de cambio a favor")
    # Importaciones: unas precintadoras de Boston, despachadas por el transitario, que adelanta los derechos y el IVA y los repercute en su factura; un recambio que se
    # despacha en el propio aeropuerto y se paga allí, y una última factura a la que le falta la declaración.
    precintadora = llamar("POST", "/productos", {"nombre": "Precintadora de mano 50 mm", "referencia": "PREC-50", "clase": "Mercaderia", "precioUnitario": 19.9, "precioCompra": 8.6, "codigoIva": "IVA21",
                                                 "unidad": "ud", "pesoNeto": 0.42, "codigoIntrastat": "84223000", "paisOrigen": "US"})["id"]
    def importar(numero, albaran, cantidad, precio, dias, internacional, origen=None):
        entrada = llamar("POST", "/compras/albaranes", {"proveedorId": boston, "fecha": (HOY - timedelta(days=dias)).isoformat(), "referencia": albaran, "almacenId": general, "internacional": internacional,
                                                        "lineas": [{"productoId": precintadora, "cantidad": cantidad, "precioUnitario": precio, "paisOrigen": origen}]})
        lineas = llamar("POST", "/compras/facturas/lineas", {"albaranes": [entrada["id"]]})["lineas"]
        return entrada, llamar("POST", "/compras/facturas", {"proveedorId": boston, "numeroFacturaProveedor": numero, "fechaFactura": (HOY - timedelta(days=dias + 4)).isoformat(),
                                                             "fecha": (HOY - timedelta(days=dias)).isoformat(), "lineas": lineas})
    def declarar(mrn, dias, facturas, entradas, gravamenes, representante=None, **mas):
        inicio = llamar("GET", "/compras/importaciones/nueva?" + "&".join(f"factura={f['id']}" for f in facturas))
        derechos = sum(importe for _, _, importe in gravamenes)
        dia = (HOY - timedelta(days=dias)).isoformat()
        return llamar("POST", "/compras/facturas", {"proveedorId": representante, "numeroFacturaProveedor": mrn, "fechaFactura": dia, "fecha": dia, "lineas": [
                {"referenciaProveedor": codigo, "descripcion": nombre, "cantidad": 1, "precioUnitario": importe, "imputa": {"reparto": "PorImporte", "albaranes": [e["id"] for e in entradas]}} for codigo, nombre, importe in gravamenes],
            "dua": {"clase": "Importacion", "valorEnAduana": inicio["valorEnAduana"], "facturas": [f["id"] for f in facturas], "impuestos": [{"codigoIva": "IVA21", "base": round(inicio["valorEnAduana"] + derechos, 2)}], **mas}})
    entrada, maritima = importar("BP-10498", "PL-5521", 140, 9.2, 16, {"modo": "1", "contenedor": "MSCU4821905", "precinto": "FX-4471820", "medio": "MSC Aurora 451E", "conocimiento": "MEDUBO448217",
                                                                                 "lugarCarga": "Boston", "lugarDescarga": "Valencia", "paisExpedicion": "US"})
    despacho = declarar(f"{HOY.year % 100}ES00461110042157", 15, [maritima], [entrada], [("A00", "Derechos de importación", 20.18)], transitario, pago="Representante", aduana="ES004611 Valencia marítima")
    suplido = llamar("GET", f"/compras/facturas/nueva?proveedorId={transitario}")["conceptos"]
    suplido = llamar("POST", "/compras/facturas/lineas", {"proveedorId": transitario, "conceptos": [c for c in suplido if c["origen"] == "Dua"]})["lineas"]
    del_transitario = llamar("POST", "/compras/facturas", {"proveedorId": transitario, "numeroFacturaProveedor": "TP-3302", "fechaFactura": (HOY - timedelta(days=13)).isoformat(), "fecha": (HOY - timedelta(days=12)).isoformat(),
        "concepto": "Despacho de importación", "lineas": [*suplido, {"descripcion": "Despacho de aduana y gestión documental", "cantidad": 1, "precioUnitario": 95, "codigoIva": "IVA21", "cuenta": "624",
                                                                     "imputa": {"reparto": "PorImporte", "albaranes": [entrada["id"]]}}]})
    entrada, aerea = importar("BP-10533", "PL-5570", 30, 9.6, 8, {"modo": "4", "medio": "IB6166", "conocimiento": "075-41872236", "lugarCarga": "Boston Logan (BOS)", "lugarDescarga": "Madrid-Barajas (MAD)"}, origen="MX")
    en_aeropuerto = declarar(f"{HOY.year % 100}ES00280110098841", 8, [aerea], [entrada], [("A00", "Derechos de importación", 4.51)], pago="Aduana", aduana="ES002801 Madrid-Barajas aeropuerto")
    _, sin_declarar = importar("BP-10587", "PL-5634", 60, 9.2, 2, {"modo": "4", "medio": "IB6166", "conocimiento": "075-41880954", "lugarCarga": "Boston Logan (BOS)", "lugarDescarga": "Madrid-Barajas (MAD)"})
    paso(f"importaciones: {despacho['numeroCompleto']}, liquidada con la factura {del_transitario['numeroCompleto']} del transitario; {en_aeropuerto['numeroCompleto']}, por pagar a la aduana, y la factura "
         f"{sin_declarar['numeroCompleto']}, pendiente de DUA")
    # Impuesto de los envases de plástico: film comprado en Francia, con parte reenviada a Portugal, y el trimestre anterior ya declarado y
    # pagado; en este hay otra compra, unas tarrinas devueltas y otras rotas por apuntar, y bandejas compradas aquí y vendidas fuera (A22).
    print("Impuesto de los envases de plástico")
    llamar("PUT", "/impuesto-plastico/datos", {"cipFabricante": "ES00046FP001A", "cipAdquirente": "ES00046AP002B", "mensual": False, "contactoNombre": "Marina Soler",
                                               "contactoTelefono": "963 410 000", "contactoEmail": "administracion@coreevolution.example"})
    inicio = date(anio, (mes_actual - 1) // 3 * 3 + 1, 1)
    anterior = date(inicio.year - 1, 10, 1) if inicio.month == 1 else date(inicio.year, inicio.month - 3, 1)
    frances = llamar("POST", "/proveedores", {"nombre": "Films du Midi SARL", "nifIva": "FR12345678901", "pais": "FR", "poblacion": "Perpignan", "calle": "Avenue de l'Espace 12", "codigoPostal": "66000",
                                              "regimenIva": "Intracomunitario"})["id"]
    portugues = llamar("POST", "/clientes", {"nombre": "Embalagens do Douro Lda", "nifIva": "PT501964843", "pais": "PT", "regimenIva": "Intracomunitario", "poblacion": "Vila Nova de Gaia", "calle": "Rua do Cais 40", "codigoPostal": "4400-111"})["id"]
    def comprar_film(cantidad, salida, referencia):
        p = llamar("POST", "/compras/pedidos", {"proveedorId": frances, "fecha": salida.isoformat(), "lineas": [{"productoId": film, "descripcion": "Film estirable 500 mm", "cantidad": cantidad, "precioUnitario": 6.4}]})
        llamar("POST", f"/compras/pedidos/{p['id']}/confirmar")
        llamar("POST", f"/compras/pedidos/{p['id']}/recibir", {"referencia": referencia, "almacenId": general, "fechaSalida": salida.isoformat(), "lineas": [{"lineaPedidoId": p["lineas"][0]["id"], "cantidad": cantidad}]})
        llamar("POST", f"/compras/pedidos/{p['id']}/facturar", {"numeroFacturaProveedor": referencia.replace("BL", "FA"), "fechaFactura": min(salida + timedelta(days=5), HOY).isoformat()})
    def vender_fuera(articulo, cantidad, dia):
        return llamar("POST", "/facturas", {"clienteId": portugues, "fechaEmision": dia.isoformat(), "diasVencimiento": 60, "lineas": [{"productoId": articulo, "cantidad": cantidad}]})
    comprar_film(60, anterior + timedelta(days=20), "BL-7741")
    llamar("POST", "/compras/facturas", {"proveedorId": frances, "numeroFacturaProveedor": "FA-7755", "fechaFactura": (anterior + timedelta(days=28)).isoformat(), "fecha": (anterior + timedelta(days=30)).isoformat(),
                                         "concepto": "Formación en el uso del film", "lineas": [{"descripcion": "Formación en planta", "cantidad": 1, "precioUnitario": 240, "cuenta": "623"}]})
    una = vender_fuera(film, 15, anterior + timedelta(days=72))
    presentada = llamar("POST", "/impuesto-plastico/presentadas", {
        "actividad": "Adquirente", "ejercicio": anterior.year, "periodo": f"{(anterior.month - 1) // 3 + 1}T", "fecha": min(inicio + timedelta(days=11), HOY).isoformat(), "destino": "Ingresar",
        "justificante": "5921234567890"})
    llamar("POST", f"/impuesto-plastico/presentadas/{presentada['id']}/pago", {"fecha": min(inicio + timedelta(days=18), HOY).isoformat()})
    comprar_film(25, max(inicio, HOY - timedelta(days=12)), "BL-7902")
    sobra = next(a for a in llamar("GET", f"/compras/devoluciones/por-devolver?proveedorId={frances}") if a["referencia"] == "BL-7902")
    devolucion_film = llamar("POST", "/compras/devoluciones", {"causa": "Exceso", "autorizacion": "RET-0457", "transportistaId": ebx, "portes": "Debidos", "bultos": 1, "pesoKg": 13, "observaciones": "Recogida en el muelle 2, de 8:00 a 14:00.",
                                                             "lineas": [{"lineaAlbaranId": sobra["lineas"][0]["lineaAlbaranId"], "cantidad": 5}]})
    paso(f"devolución {devolucion_film['numeroCompleto']} a Francia, pendiente de que la recoja el transportista")
    otra = vender_fuera(bandeja, 3000, max(inicio, HOY - timedelta(days=3)))
    # Un descuento por lo que suman las dos, de trimestres distintos: una sola rectificativa con lo que cambia, y el 349 corrige el trimestre que ya se declaró.
    rapel = llamar("POST", "/facturas/rectificar", {"facturaIds": [una["id"], otra["id"]], "metodo": "Diferencias", "causa": "DescuentoPosterior", "motivo": "Rápel del semestre",
        "lineas": [{"descripcion": "Rápel del semestre", "cantidad": 1, "precioUnitario": -25}]})
    paso(f"rectificativa {rapel['numeroCompleto']}: un descuento de 25 € repartido entre las facturas {una['numeroCompleto']} y {otra['numeroCompleto']} a Portugal")
    tarrinas = llamar("POST", "/facturas", {"clienteId": clientes[3], "lineas": [{"productoId": productos["TARRINA"], "cantidad": 1000}]})
    llamar("POST", "/facturas/rectificar", {"facturaIds": [tarrinas["id"]], "metodo": "Diferencias", "causa": "DevolucionMercancia", "motivo": "Devuelve 200 tarrinas",
        "lineas": [{"lineaId": tarrinas["lineas"][0]["id"], "cantidad": 800}]})
    # Las tarrinas se pagaron al contado, así que lo de esas 200 queda a favor del cliente. En la otra ya está descontado de su siguiente factura.
    carteles = llamar("POST", "/facturas", {"clienteId": clientes[0], "lineas": [{"descripcion": "Cartel de feria", "cantidad": 10, "precioUnitario": 12, "codigoIva": "IVA21"}]})
    llamar("POST", "/cobros", {"facturaId": carteles["id"], "importe": carteles["total"], "metodo": "Transferencia"})
    menos_carteles = llamar("POST", f"/facturas/{carteles['id']}/rectificar", {"causa": "ErrorImporte", "motivo": "Llegaron ocho", "lineas": [{"descripcion": "Cartel de feria", "cantidad": 8, "precioUnitario": 12, "codigoIva": "IVA21"}]})
    lona = llamar("POST", "/facturas", {"clienteId": clientes[0], "lineas": [{"descripcion": "Lona para la entrada", "cantidad": 1, "precioUnitario": 90, "codigoIva": "IVA21"}]})
    a_favor = round(carteles["total"] - menos_carteles["total"], 2)
    llamar("POST", f"/facturas/{menos_carteles['id']}/compensar", {"facturas": [{"facturaId": lona["id"], "importe": a_favor}]})
    paso(f"2 facturas cobradas que luego bajan: una deja dinero a favor del cliente y lo de la otra ({a_favor:.2f} €) se descuenta de la {lona['numeroCompleto']}")
    # Lo que no se cobra: a un hotel ya se le reclamó y se ha recuperado el IVA de una factura, le falta reclamar otra y la última aún es reciente; y una tienda acaba de entrar en concurso.
    def hace(dias):
        return (HOY - timedelta(days=dias)).isoformat()
    def vender_a(cliente, dias, concepto, precio):
        return llamar("POST", "/facturas", {"clienteId": cliente, "fechaEmision": hace(dias), "diasVencimiento": 30, "lineas": [{"descripcion": concepto, "cantidad": 1, "precioUnitario": precio, "codigoIva": "IVA21"}]})
    hotel = llamar("POST", "/clientes", {"nombre": "Hotel Mirador del Cabo SA", "nifFiscal": "A28123453", "calle": "Paseo del Faro 1", "codigoPostal": "12598", "poblacion": "Peñíscola", "provincia": "Castellón",
                                         "email": "contabilidad@miradordelcabo.example"})["id"]
    quiebra = llamar("POST", "/clientes", {"nombre": "Regalos Turia SL", "nifFiscal": "B98765431", "calle": "Calle de la Paz 14", "codigoPostal": "46003", "poblacion": "Valencia", "provincia": "Valencia",
                                           "email": "hola@regalosturia.example"})["id"]
    impagadas = [vender_a(hotel, dias, concepto, precio) for dias, concepto, precio in ((240, "Folletos de temporada", 1800), (205, "Cartas del restaurante", 640), (120, "Tarjetones de boda", 310))]
    vender_a(quiebra, 75, "Bolsas impresas", 950)
    llamar("PUT", f"/clientes/{quiebra}", {"concurso": {"fechaAuto": hace(35), "fechaPublicacion": hace(28), "juzgado": "Juzgado de lo Mercantil n.º 2 de Valencia", "procedimiento": "318/2026", "administrador": "Lucía Ferrer",
                                                        "administradorEmail": "concurso.turia@ferrerabogados.example"}})
    llamar("POST", "/iva-impagados/reclamaciones", {"facturaIds": [impagadas[0]["id"]], "fecha": hace(60), "medio": "Fehaciente", "referencia": "NB20461187", "notas": "Burofax entregado y sin respuesta"})
    recuperada = llamar("POST", "/iva-impagados", {"facturaIds": [impagadas[0]["id"]], "fecha": hace(6)})["hechas"][0]
    paso(f"4 facturas que no se cobran: con la {recuperada['numero']} se ha recuperado el IVA de una, otra se puede recuperar porque el cliente está en concurso, otra hay que reclamarla y otra aún es reciente")
    llamar("POST", "/inventario/salida", {"productoId": productos["TARRINA"], "almacenId": general, "cantidad": 250, "motivo": "Rotas en la envasadora"})
    paso(f"modelo 592 del trimestre anterior presentado y pagado ({presentada['resultado']:.2f} €) y, en este, otra compra en Francia, una devolución y unas roturas por apuntar, y una venta a Portugal para el A22"
         .replace(".", ",", 1))
    # Y un pedido con más papel del que hay: en Reposición sale junto con lo que falta por sus niveles, en una sola compra.
    pedido = llamar("POST", "/pedidos-venta", {"clienteId": clientes[2], "lineas": [{"productoId": papel, "cantidad": 30}, {"productoId": productos["LIBRO"], "cantidad": 4}]})
    llamar("POST", f"/pedidos-venta/{pedido['id']}/confirmar")
    paso(f"pedido {pedido['numeroCompleto']} confirmado: falta papel para servirlo")
    # Dos entregas con mercancía peligrosa: de la primera sale su carta de porte (960 puntos: no llega a pedir todo el ADR) y la segunda
    # está sin ella, en «Desde albaranes».
    def servir(lineas, cliente=2, **transporte):
        p = llamar("POST", "/pedidos-venta", {"clienteId": clientes[cliente], "lineas": [{"productoId": a, "cantidad": n} for a, n in lineas]})
        llamar("POST", f"/pedidos-venta/{p['id']}/confirmar")
        return llamar("POST", f"/pedidos-venta/{p['id']}/entregar", {"lineas": [{"lineaPedidoId": l["id"], "cantidad": l["cantidad"]} for l in p["lineas"]],
                                                                     "transportistaId": tba, "transportistaNombre": "Transportes Bajo Aragón SL", "portes": "Pagados", **transporte})
    con_carta = servir([(fungicida, 48), (esmalte, 10), (productos["LIBRO"], 2)], matricula="7310 JHL", conductor="Javier Lahoz Pina")
    carta = llamar("POST", "/cartas-porte", {"albaranId": con_carta["id"], "observaciones": "Descargar en la zona de fitosanitarios."})
    sin_carta = servir([(esmalte, 6), (fungicida, 8)])
    paso(f"albarán {con_carta['numeroCompleto']} con su carta de porte {carta['numeroCompleto']}, y el {sin_carta['numeroCompleto']}, que está sin ella")
    # Un reparto: en el mismo camión van dos albaranes de clientes distintos y lo de una factura que se entrega sin albarán.
    camion = {"matricula": "7310 JHL", "conductor": "Javier Lahoz Pina"}
    parada1 = servir([(productos["LIBRO"], 3), (esmalte, 2)], **camion)
    parada2 = servir([(productos["TARRINA"], 500)], cliente=3, **camion)
    parada3 = llamar("POST", "/facturas", {"clienteId": clientes[4], "lineas": [{"productoId": productos["LIBRO"], "cantidad": 2}]})
    reparto = llamar("POST", "/cartas-porte", {"observaciones": "Llamar al llegar a cada parada.",
                                               "envios": [{"albaranId": parada1["id"]}, {"albaranId": parada2["id"]}, {"facturaId": parada3["id"]}]})
    paso(f"carta de porte {reparto['numeroCompleto']} de un reparto con {len(reparto['envios'])} envíos: dos albaranes y una factura sin albarán")
    # La trazabilidad de un lote de principio a fin: del zumo se hacen packs con su propio lote y al bar le llega de los dos. Otro
    # lote, que ha entrado a prueba, espera su análisis y mientras no se sirve.
    pack = llamar("POST", "/productos", {"nombre": "Pack de 6 zumos de naranja", "referencia": "ZUMO-PACK6", "clase": "ProductoTerminado", "unidad": "pack", "precioUnitario": 13.2,
                                         "codigoIva": "IVA10", "controlarStock": True, "seguimiento": "Lote", "diasMinimosVida": 30, "pesoNeto": 6.24})["id"]
    llamar("PUT", f"/productos/{pack}/composicion", {"tipo": "Fabricacion", "costeSegunComponentes": True, "componentes": [{"componenteId": zumo, "cantidad": 6}]})
    llamar("POST", "/inventario/montaje", {"productoId": pack, "cantidad": 3, "almacenId": general, "ubicacionId": sitios["B-01"]["ubicacionId"], "lote": "PK-001",
                                           "caducidad": (HOY + timedelta(days=170)).isoformat(), "otrosCostes": 2.4})
    p = llamar("POST", "/pedidos-venta", {"clienteId": clientes[3], "lineas": [{"productoId": zumo, "cantidad": 12}, {"productoId": pack, "cantidad": 2}]})
    llamar("POST", f"/pedidos-venta/{p['id']}/confirmar")
    al_bar = llamar("POST", f"/pedidos-venta/{p['id']}/entregar", {"lineas": [{"lineaPedidoId": l["id"], "cantidad": l["cantidad"]} for l in p["lineas"]]})
    llamar("POST", "/inventario/entrada", {"productoId": zumo, "almacenId": general, "ubicacionId": sitios["B-01"]["ubicacionId"], "cantidad": 48, "costeUnitario": 1.3, "lote": "ZN-0601",
                                           "motivo": "Partida a prueba"})
    aprueba = next(l["id"] for l in llamar("GET", "/inventario/lotes?texto=ZN-0601")["lotes"])
    llamar("POST", "/inventario/lotes/bloquear", {"lotes": [aprueba], "tipo": "Cuarentena", "motivo": "A la espera del análisis de residuos", "hasta": (HOY + timedelta(days=10)).isoformat()})
    paso(f"packs hechos con uno de los lotes de zumo, servidos al bar en el {al_bar['numeroCompleto']}, y un lote en cuarentena")
    # Lo que se mueve sin comprar ni vender, con su documento: lo que ya había al empezar, una rotura, lo caducado que se tira, lo que gasta la oficina, lo
    # que se corrige al contar y unas muestras aún en borrador. Queda un lote caducado por dar de baja.
    motivos = {m["codigo"]: m["id"] for m in llamar("GET", "/inventario/motivos")}

    def documento(tipo, motivo, lineas, registrar=True, **mas):
        return llamar("POST", "/inventario/documentos", {"tipo": tipo, "almacenId": general, "motivoId": motivos[motivo], "lineas": lineas, "registrar": registrar, **mas})

    nevera = {"productoId": zumo, "ubicacionId": sitios["B-01"]["ubicacionId"]}
    documento("Entrada", "INICIAL", [
        {**nevera, "cantidad": 18, "lote": "ZN-0288", "caducidad": (HOY - timedelta(days=5)).isoformat(), "costeUnitario": 1.2},
        {**nevera, "cantidad": 6, "lote": "ZN-0301", "caducidad": (HOY - timedelta(days=1)).isoformat(), "costeUnitario": 1.2}], persona="Rosa, del almacén")
    documento("Salida", "CADUCADO", [{**nevera, "cantidad": 18, "lote": "ZN-0288", "exacta": True}], persona="Gestor de residuos", referencia="DI-2291")
    documento("Salida", "ROTURA", [{"productoId": esmalte, "cantidad": 1}, {"productoId": productos["TARRINA"], "cantidad": 40}], observaciones="Cayó un palé al descargar el camión.")
    documento("Consumo", "CONSUMO", [{"productoId": papel, "cantidad": 3}, {"productoId": esmalte, "cantidad": 1, "observaciones": "Pintar la puerta del muelle"}],
              centroCosteId=centros["ADM"], persona="Laura, de administración")
    sitio = next(e for e in llamar("GET", f"/inventario/stock/producto/{papel}") if e["almacenId"] == general and e["cantidad"] > 1)
    documento("Regularizacion", "INVENTARIO", [{"productoId": papel, "ubicacionId": sitio["ubicacionId"], "lote": sitio["lote"], "cantidad": sitio["cantidad"] - 1}], persona="Rosa, del almacén")
    documento("Salida", "MUESTRA", [{"productoId": zumo, "cantidad": 6}, {"productoId": productos["LIBRO"], "cantidad": 1}], registrar=False, observaciones="Para la feria de enero.")
    paso("5 documentos de almacén registrados (existencias iniciales, caducado, rotura, consumo y recuento) y unas muestras en borrador")
    # Tres viajes a la tienda: uno recibido con dos libros mojados, que se dan de baja; otro que sigue de camino, y el siguiente, preparado.
    def traspaso(lineas, registrar=True, **mas):
        return documento("Traspaso", "REPONER", lineas, registrar, almacenDestinoId=tienda, recepcionAparte=True, **mas)

    viaje = traspaso([{"productoId": productos["LIBRO"], "cantidad": 6}, {"productoId": papel, "cantidad": 4}], transportistaId=tba, matricula="7310 JHL", bultos=2, persona="Javier Lahoz Pina")
    lineas = [{"lineaId": l["id"], "cantidad": l["cantidad"]} for l in viaje["lineas"]]
    libro = next(i for i, l in enumerate(viaje["lineas"]) if l["productoId"] == productos["LIBRO"])
    lineas[libro] = {**lineas[libro], "cantidad": lineas[libro]["cantidad"] - 2, "falta": "SeDaDeBaja"}
    llamar("POST", f"/inventario/documentos/{viaje['id']}/recibir", {"persona": "Sofía, de la tienda", "motivoId": motivos["ROTURA"], "observaciones": "Dos libros llegaron mojados.", "lineas": lineas})
    traspaso([{"productoId": zumo, "cantidad": 12}], bultos=2, persona="Rosa, del almacén")
    traspaso([{"productoId": papel, "cantidad": 2}], registrar=False)
    paso("3 traspasos a la tienda: uno recibido con dos libros mojados, uno en camino y otro sin enviar")
    # Lo apartado: a un pedido del bar se le da el lote del que probó, y a mano se guardan unos zumos para la feria y dos libros para un cliente.
    zumos_bar = llamar("POST", "/pedidos-venta", {"clienteId": clientes[3], "almacenId": general, "lineas": [{"productoId": zumo, "cantidad": 10}]})
    llamar("POST", f"/pedidos-venta/{zumos_bar['id']}/confirmar")
    del_bar = next(r for r in llamar("GET", f"/inventario/reservas?productoId={zumo}")["reservas"] if r["origenId"] == zumos_bar["id"])
    en_general = next(a for a in llamar("GET", f"/inventario/disponibilidad/{zumo}")["porAlmacen"] if a["almacenId"] == general)
    hueco = max((h for h in en_general["huecos"] if h["estado"] == "Servible" and h["lote"]), key=lambda h: h["cantidad"])
    llamar("PUT", f"/inventario/reservas/{del_bar['id']}", {"almacenId": general, "ubicacionId": hueco["ubicacionId"], "lote": hueco["lote"], "cantidad": min(6, hueco["cantidad"]), "referencia": del_bar["referencia"],
                                                              "clienteId": clientes[3], "dejarResto": True})
    llamar("POST", "/inventario/reservas", {"productoId": zumo, "almacenId": general, "cantidad": 6, "referencia": "Feria de enero", "venceEl": (HOY + timedelta(days=20)).isoformat(), "observaciones": "Para dar a probar en el puesto"})
    llamar("POST", "/inventario/reservas", {"productoId": productos["LIBRO"], "almacenId": tienda, "cantidad": 2, "referencia": "Los recoge el viernes", "clienteId": clientes[2], "venceEl": (HOY + timedelta(days=4)).isoformat()})
    paso(f"reservas: el lote {hueco['lote']} de zumo para el pedido {zumos_bar['numeroCompleto']}, y dos hechas a mano con su fecha")
    # Lo que se cuenta: la tienda, ya regularizada (falta un libro); el papel del general, pendiente de revisar, y la nevera, a medio contar y a ciegas.
    def recuento(almacen, **mas):
        return llamar("POST", "/inventario/recuentos", {"almacenId": almacen, **mas})

    def contar(r, lineas, *pasos):
        llamar("PUT", f"/inventario/recuentos/{r['id']}/conteo", {"lineas": lineas})
        for p in pasos:
            llamar("POST", f"/inventario/recuentos/{r['id']}/{p}")

    r = recuento(tienda, descripcion="Inventario de la tienda")
    falta = next(l["id"] for l in r["detalle"] if l["productoId"] == productos["LIBRO"] and l["stockTeorico"] > 0)
    contar(r, [{"lineaId": l["id"], "cantidad": l["stockTeorico"] - (1 if l["id"] == falta else 0), "observaciones": "Falta el del escaparate" if l["id"] == falta else None} for l in r["detalle"]], "contado", "aplicar")
    r = recuento(general, articulos=[papel, esmalte])
    contar(r, [{"lineaId": l["id"], "cantidad": max(0, l["stockTeorico"] + (2 if i == 0 else -1 if i == 1 else 0))} for i, l in enumerate(r["detalle"])], "contado")
    r = recuento(general, descripcion="Nevera", ubicacionDesde="B-01", ubicacionHasta="B-01", ciego=True)
    contar(r, [{"lineaId": r["detalle"][0]["id"], "cantidad": 5}])
    paso("3 recuentos: el de la tienda, regularizado; uno por revisar, y el de la nevera, a ciegas y a medias")
    # Más packs, con su orden: salen los zumos y cada pack entra a lo que ha costado, con la mano de obra.
    orden = llamar("POST", "/produccion/ordenes", {"productoId": pack, "cantidad": 2, "almacenId": general})["id"]
    llamar("POST", f"/produccion/ordenes/{orden}/iniciar")
    llamar("POST", f"/produccion/ordenes/{orden}/terminar", {"lotes": [{"codigo": "PK-002", "caducidad": (HOY + timedelta(days=165)).isoformat()}], "otrosCostes": 1.8})
    paso("1 orden de fabricación terminada, con lo que ha costado cada unidad")
    # Albaranes en todos sus estados. Al ayuntamiento se le lleva el menú del comedor cada semana: dos entregas (del mismo mes) ya van en una factura y otras dos
    # esperan la siguiente; una más, hecha sin pedido, lleva un pack sin precio. A Talleres Ebro se le ha facturado una parte y se le anula uno que no era
    # suyo, y la sesión de prueba de Nébula no se cobra. El bar pide sus albaranes con precios, y en uno se lleva parte de dos pedidos, con su lote, el
    # film de su presupuesto y un paquete de papel que pidió al cargar.
    # El bar quiere todo lo que pide en un solo albarán y una factura por pedido cada semana; Talleres Ebro, un albarán por pedido y una factura por cada
    # número de pedido suyo.
    llamar("PUT", f"/clientes/{clientes[3]}", {"albaranValorado": True, "agrupacionAlbaran": "Juntos", "agrupacionFactura": "PorPedido", "periodicidadFactura": "Semanal"})
    llamar("PUT", f"/clientes/{clientes[2]}", {"agrupacionAlbaran": "UnoPorPedido", "agrupacionFactura": "PorReferencia"})

    def pedir(cliente, lineas, referencia=None, hace=0):
        p = llamar("POST", "/pedidos-venta", {"clienteId": clientes[cliente], "fecha": (HOY - timedelta(days=hace)).isoformat(), "referencia": referencia, "lineas": [{"productoId": a, "cantidad": n} for a, n in lineas]})
        llamar("POST", f"/pedidos-venta/{p['id']}/confirmar")
        return p

    def entregar(cliente, lineas, hace=0, referencia=None, **mas):
        p = pedir(cliente, [(productos[a], n) for a, n in lineas], referencia, hace)
        return llamar("POST", f"/pedidos-venta/{p['id']}/entregar", {"lineas": [{"lineaPedidoId": l["id"], "cantidad": l["cantidad"]} for l in p["lineas"]],
                                                                     "fecha": (HOY - timedelta(days=hace)).isoformat(), **mas})

    comedor = {"direccionEnvio": "Comedor escolar, avenida de Aragón 12, 44600 Alcañiz", "referencia": "Expte. 114/COM"}
    semanas = [entregar(4, [("MENU", n)], min(hace, HOY.day - 1), **comedor) for n, hace in [(85, 21), (92, 14), (88, 7), (90, 2)]]
    junta = llamar("POST", "/albaranes-venta/facturar", {"albaranIds": [a["id"] for a in semanas[:2]]})
    llamar("POST", "/albaranes-venta", {"clienteId": clientes[4], "fecha": (HOY - timedelta(days=min(1, HOY.day - 1))).isoformat(), "notasInternas": "El precio del pack se acuerda con Intervención.",
                                        "lineas": [{"productoId": productos["PACK-BIENV"], "cantidad": 6, "sinPrecio": True}, {"productoId": productos["MENU"], "cantidad": 6}]})
    parte = entregar(2, [("LOTE-FORM", 10)], 6, referencia="PC-2291")
    llamar("POST", "/albaranes-venta/facturar", {"albaranIds": [parte["id"]], "lineas": [{"lineaAlbaranId": parte["lineas"][0]["id"], "cantidad": 4}]})
    equivocado = entregar(2, [("LIBRO", 1)], 3)
    llamar("POST", f"/albaranes-venta/{equivocado['id']}/anular", {"motivo": "Se apuntó a otro cliente"})
    muestra = entregar(0, [("CURSO", 1)], 12)
    llamar("POST", f"/albaranes-venta/{muestra['id']}/cerrar", {"motivo": "Sesión de prueba, no se cobra"})
    paso(f"8 albaranes más: 2 del ayuntamiento en la factura {junta['numeroCompleto']}, uno facturado en parte, uno sin precio, uno cerrado sin factura y uno anulado")
    zumos, packs = pedir(3, [(zumo, 12)]), pedir(3, [(pack, 1), (zumo, 6)])
    del_presupuesto = next(l["id"] for l in llamar("GET", f"/presupuestos/{oferta['id']}")["lineas"] if l["productoId"] == film)
    varios = llamar("POST", "/albaranes-venta", {"clienteId": clientes[3], "referencia": "Reparto de la mañana", "lineas": [
        {"pedidoId": zumos["id"], "lineaPedidoId": zumos["lineas"][0]["id"], "cantidad": 8, "lote": "ZN-0533"},
        {"pedidoId": packs["id"], "lineaPedidoId": packs["lineas"][0]["id"], "cantidad": 1, "lote": "PK-002"},
        {"presupuestoId": oferta["id"], "lineaPresupuestoId": del_presupuesto, "cantidad": 2}, {"productoId": papel, "cantidad": 1}]})
    paso(f"albarán {varios['numeroCompleto']} al bar con lo de dos pedidos, su presupuesto y algo suelto; le quedan 4 zumos de uno y 6 del otro")
    # Lo que devuelven los clientes: el bar, unos zumos ya facturados, que se apartan y se le abonan; un ticket del mostrador, que falta por abonar; y una editorial, que
    # aún no ha llegado y de la que una parte no estaba facturada.
    causas = {m["codigo"]: m["id"] for m in llamar("GET", "/motivos-incidencia")}
    llamar("POST", "/albaranes-venta/facturar", {"albaranIds": [al_bar["id"]]})
    zumos_malos = llamar("POST", "/devoluciones-venta", {"motivoId": causas["DEFECTO"], "explicacion": "Tres botellas hinchadas", "referencia": "Marisa, por teléfono",
                                                        "lineas": [{"albaranId": al_bar["id"], "lineaAlbaranId": al_bar["lineas"][0]["id"], "cantidad": 3}]})
    abonada = llamar("POST", f"/devoluciones-venta/{zumos_malos['id']}/abonar", {"motivo": "Botellas defectuosas"})["abonos"][0]
    ticket = llamar("POST", "/tickets", {"lineas": [{"productoId": productos["LIBRO"], "descripcion": "Libro", "cantidad": 2, "precioUnitario": 18.5, "codigoIva": "IVA4"}]})
    del_mostrador = llamar("POST", "/devoluciones-venta", {"motivoId": causas["NOQUIERE"], "lineas": [{"facturaId": ticket["id"], "lineaFacturaId": ticket["lineas"][0]["id"], "cantidad": 1}]})
    por_llegar = llamar("POST", "/devoluciones-venta", {"motivoId": causas["SOBRA"], "recibida": False, "transportistaId": tba, "bultos": 1, "referencia": "RMA-2291",
                                                       "lineas": [{"albaranId": parte["id"], "lineaAlbaranId": parte["lineas"][0]["id"], "cantidad": 7}]})
    paso(f"3 devoluciones: la {zumos_malos['numeroCompleto']} del bar, abonada con la {abonada['numero']}; la {del_mostrador['numeroCompleto']} de un ticket, por abonar, y la {por_llegar['numeroCompleto']}, que está por llegar")
    # Lo que reclaman: el bar, un paquete de papel mojado, que se le repone, y un precio que no es el que recuerda, al que se le dice que no; el ayuntamiento, unos menús
    # que no llegaron, reconocidos en parte y por abonar; y una editorial, un retraso que nadie ha contestado todavía y ya está fuera de plazo.
    def reclamar(cliente, motivo, descripcion, lineas=(), hace=0, **mas):
        return llamar("POST", "/reclamaciones-venta", {"clienteId": clientes[cliente], "motivoId": causas[motivo], "descripcion": descripcion, "fecha": (HOY - timedelta(days=hace)).isoformat(),
                                                       "lineas": [{"albaranId": a["id"], "lineaAlbaranId": l["id"], "cantidad": n, **suyo} for a, l, n, suyo in lineas], **mas})

    quien = llamar("GET", "/reclamaciones-venta/opciones")["responsables"][0]["id"]
    de_papel = next(l for l in varios["lineas"] if l["productoId"] == papel)
    mojado = reclamar(3, "ROTURA", "El paquete de papel llegó mojado y no se puede usar.", [(varios, de_papel, 1, {})], canal="Telefono", contacto="Marisa, desde la barra", responsableId=quien)
    llamar("POST", f"/reclamaciones-venta/{mojado['id']}/resolver", {"acepta": True, "respuesta": "Sentimos lo ocurrido. Le mandamos otro paquete con el próximo reparto, sin coste.",
                                                                    "lineas": [{"lineaId": mojado["lineas"][0]["id"], "compensacion": "Reposicion", "cantidad": 1}]})
    otro_papel = llamar("POST", f"/reclamaciones-venta/{mojado['id']}/reponer", {})["hechas"][0]
    caro = reclamar(3, "PRECIO", "Dice que el zumo le salía más barato el año pasado.", [(al_bar, al_bar["lineas"][0], 2, {})], canal="Comercial", contacto="Marisa")
    llamar("POST", f"/reclamaciones-venta/{caro['id']}/resolver", {"acepta": False, "respuesta": "El precio es el de la tarifa vigente, que le enviamos en enero. No hay diferencia que abonar."})
    menus = reclamar(4, "FALTA", "Del reparto faltaban doce menús. Tuvieron que comprarlos fuera.", [(semanas[1], semanas[1]["lineas"][0], 12, {})], min(9, HOY.day - 1), canal="Correo",
                     contacto="Intervención", referencia="Reg. 2291/E", responsableId=quien, notasInternas="El conductor recuerda haber descargado todas las cajas. Hay foto del muelle.")
    llamar("POST", f"/reclamaciones-venta/{menus['id']}/apuntes", {"texto": "Hablado con cocina: salieron ocho menús de menos."})
    llamar("POST", f"/reclamaciones-venta/{menus['id']}/resolver", {"acepta": True, "respuesta": "Hemos comprobado que faltaron ocho menús. Se los abonamos.",
                                                                   "lineas": [{"lineaId": menus["lineas"][0]["id"], "compensacion": "Abono", "importe": round(menus["lineas"][0]["importeReclamado"] * 8 / 12, 2)}]})
    tarde = reclamar(2, "RETRASO", "El curso empezó sin los lotes de formación: llegaron dos días después de lo acordado.", [(parte, parte["lineas"][0], 10, {"importe": 0})], 5, canal="EnPersona", contacto="Compras",
                     referencia="PC-2291", contestarAntesDe=(HOY - timedelta(days=2)).isoformat())
    paso(f"4 reclamaciones: la {mojado['numeroCompleto']}, repuesta con el albarán {otro_papel['numero']}; la {caro['numeroCompleto']}, a la que se dice que no; la {menus['numeroCompleto']}, por abonar, y la "
         f"{tarde['numeroCompleto']}, sin contestar y fuera de plazo")
    # Pedidos con su día de entrega, para «Entregar pedidos en bloque»: el del bar era para ayer; de tarrinas piden dos clientes más de lo que hay, así que
    # el segundo se queda con lo que sobre, y el del ayuntamiento es para la semana que viene.
    def para(cliente, dias, lineas, **mas):
        p = llamar("POST", "/pedidos-venta", {"clienteId": clientes[cliente], "fecha": (HOY - timedelta(days=3)).isoformat(), "fechaEntrega": (HOY + timedelta(days=dias)).isoformat(),
                                              "lineas": [{"productoId": a, "cantidad": n} for a, n in lineas], "confirmar": True, **mas})
        return llamar("GET", f"/pedidos-venta/{p['id']}")

    llamar("PUT", f"/pedidos-venta/{zumos['id']}/fecha-entrega", {"fecha": HOY.isoformat()})
    para(3, -1, [(papel, 2), (zumo, 6)], solicitadoPor="Marisa, desde la barra", via="Telefono", urgente=True, notasInternas="Entregar antes de las 11: a mediodía no pueden atender.")
    tarrina = productos["TARRINA"]
    hay_tarrinas = int(llamar("GET", f"/inventario/disponibilidad/{tarrina}")["disponibleTotal"])
    para(2, 0, [(tarrina, max(1, hay_tarrinas - 120)), (productos["LIBRO"], 1)], referencia="PC-2304", solicitadoPor="Compras", via="Email")
    para(0, 0, [(tarrina, 200)], via="Comercial")
    para(4, 7, [(productos["MENU"], 95)], **comedor)
    paso("4 pedidos con su día de entrega: uno de ayer, dos de hoy que piden más tarrinas de las que hay y otro para la semana que viene")
    # Otro a medio apuntar, que paga distinto de lo que dice su ficha, y uno del que se entregó casi todo y el resto ya no lo quieren.
    para(2, 5, [(papel, 12), (esmalte, 6)], confirmar=False, solicitadoPor="Jorge, del taller", via="WhatsApp", formaPagoId=formas["efectivo"], observaciones="Recogen ellos en el almacén.")
    corto = para(2, 0, [(papel, 20)], referencia="PC-2288", via="Mostrador")
    llamar("POST", f"/pedidos-venta/{corto['id']}/entregar", {"lineas": [{"lineaPedidoId": corto["lineas"][0]["id"], "cantidad": 18}]})
    llamar("POST", f"/pedidos-venta/{corto['id']}/dar-por-servido", {"motivo": "Con 18 les basta"})
    paso(f"un pedido en borrador que se cobrará al contado y el {corto['numeroCompleto']}, servido con 18 de 20 y el resto dado por servido")
    # Cargos y abonos: los que se aplican siempre (la ecotasa, dentro del precio; la gestión, a la hostelería y aparte) y un presupuesto con los suyos.
    llamar("POST", "/parametros/cargos-defecto", {"concepto": "Ecotasa", "valor": 0.05, "calculo": "PorKilo", "destino": "EnElPrecio", "orden": 10})
    llamar("POST", "/parametros/cargos-defecto", {"concepto": "Gastos de gestión", "valor": 2, "codigoIva": "IVA21", "destino": "Aparte", "orden": 20, "ambito": "TipoCliente", "tipoClienteDestino": "Hostelería"})
    con_portes = llamar("POST", "/presupuestos", {"clienteId": clientes[2], "diasValidez": 15, "omitirCargosDefecto": True, "cabecera": {"portes": "Pagados", "observaciones": "Precios con el transporte incluido."},
                                                  "lineas": [{"productoId": esmalte, "cantidad": 40}, {"productoId": papel, "cantidad": 20}], "cargos": [
        {"concepto": "Ecotasa", "valor": 0.05, "calculo": "PorKilo", "destino": "EnElPrecio", "porDefecto": True},
        {"concepto": "Transporte", "valor": 90, "calculo": "Importe", "destino": "EnElPrecio", "reparto": "PorKilos", "acreedorId": acreedor_tba},
        {"concepto": "Seguro de la mercancía", "valor": 1, "calculo": "Porcentaje", "destino": "SoloCoste"},
        {"concepto": "Envases", "valor": 0.5, "codigoIva": "IVA21", "calculo": "PorBulto", "destino": "Aparte"}]})
    paso(f"2 cargos que se aplican siempre y el presupuesto {con_portes['numeroCompleto']} con el transporte en el precio, los envases aparte y el seguro como coste")
    # Uno guardado para elegirlo, con su cuenta y el transportista al que se le paga, y dos ventas que lo llevan: una ya facturada y otra solo entregada.
    llamar("POST", "/parametros/cargos-defecto", {"concepto": "Portes urgentes", "valor": 38, "codigoIva": "IVA21", "destino": "Aparte", "orden": 30, "ambito": "AMano", "cuenta": "75900001",
                                                  "acreedorId": acreedor_tba, "sinComision": True})
    urgentes = {"concepto": "Portes urgentes", "valor": 38, "codigoIva": "IVA21", "destino": "Aparte", "cuenta": "75900001", "acreedorId": acreedor_tba, "sinComision": True}
    con_acreedor = llamar("POST", "/facturas", {"clienteId": clientes[2], "omitirCargosDefecto": True, "lineas": [{"productoId": papel, "cantidad": 30}], "cargos": [
        urgentes, {"concepto": "Mediación", "valor": 2, "calculo": "Porcentaje", "destino": "SoloCoste", "acreedorId": acreedor_agente}]})
    por_facturar = llamar("POST", "/albaranes-venta", {"clienteId": clientes[2], "omitirCargosDefecto": True, "lineas": [{"productoId": esmalte, "cantidad": 6}], "cargos": [
        {"concepto": "Transporte", "valor": 24, "calculo": "Importe", "destino": "EnElPrecio", "acreedorId": acreedor_tba}]})
    paso(f"los portes urgentes, guardados para elegirlos, y lo que se debe por ellos al transportista en {con_acreedor['numeroCompleto']} y en {por_facturar['numeroCompleto']}, sin facturar")
    # El transportista factura los portes urgentes, algo más caros de lo previsto. Lo del albarán queda pendiente de su factura.
    de_portes = llamar("POST", "/compras/facturas/lineas", {"proveedorId": acreedor_tba, "conceptos": [
        {"origen": "Factura", "documentoId": con_acreedor["id"], "fecha": con_acreedor["fechaEmision"][:10], "concepto": "Portes urgentes", "destino": "Aparte"}]})["lineas"][0]
    del_transportista = llamar("POST", "/compras/facturas", {"proveedorId": acreedor_tba, "numeroFacturaProveedor": "TBA-2207", "fechaFactura": HOY.isoformat(), "lineas": [
        {"descripcion": de_portes["descripcion"], "cantidad": 1, "precioUnitario": 41.5, "codigoIva": "IVA21", "cuenta": "624",
         "liquida": [{c: l[c] for c in ("origen", "documentoId", "fecha", "concepto", "destino")} for l in de_portes["liquida"]]}]})
    paso(f"factura {del_transportista['numeroCompleto']} del transportista, que liquida los portes urgentes de {con_acreedor['numeroCompleto']}")
    # Por línea: la impresión del logotipo es solo del papel y el descuento, solo del esmalte; los portes, de todo el pedido.
    por_linea = llamar("POST", "/pedidos-venta", {"clienteId": clientes[2], "confirmar": True, "omitirCargosDefecto": True, "referencia": "Oficina nave 2", "lineas": [{"productoId": papel, "cantidad": 50}, {"productoId": esmalte, "cantidad": 10}], "cargos": [
        {"concepto": "Impresión del logotipo", "valor": 0.35, "calculo": "PorUnidad", "destino": "Aparte", "linea": 1},
        {"concepto": "Preparación de la plancha", "valor": 25, "destino": "Aparte", "linea": 1},
        {"concepto": "Descuento de campaña", "valor": 5, "calculo": "Porcentaje", "esAbono": True, "destino": "Aparte", "linea": 2},
        {"concepto": "Portes", "valor": 18, "codigoIva": "IVA21", "destino": "Aparte"}]})
    paso(f"el pedido {por_linea['numeroCompleto']}, con conceptos adicionales de una línea y los portes de todo el documento")
    # Un suplido: la tasa que se pagó en nombre del cliente se le cobra tal cual, sin IVA y fuera de la base.
    con_suplido = llamar("POST", "/facturas", {"clienteId": clientes[2], "omitirCargosDefecto": True, "referencia": "Reforma nave 1", "lineas": [{"productoId": esmalte, "cantidad": 12}, {"descripcion": "Gestión de la licencia de obra", "cantidad": 1, "precioUnitario": 90, "codigoIva": "IVA21"}],
                                               "cargos": [{"concepto": "Tasa municipal de la licencia de obra", "valor": 64.2, "destino": "Suplido", "justificante": "Liquidación 2026/1187"}]})
    paso(f"la {con_suplido['numeroCompleto']}, con la tasa de la licencia que se pagó por el cliente")

    # Presupuestos en cada estado: uno que va por la segunda versión, otro que caduca pasado mañana, uno caducado, uno rechazado, y uno aceptado del que ha salido
    # su pedido.
    def ofrecer(cliente, hace, dias, lineas, **cabecera):
        dia = HOY - timedelta(days=hace)
        return llamar("POST", "/presupuestos", {"clienteId": clientes[cliente], "fecha": dia.isoformat(), "validez": (dia + timedelta(days=dias)).isoformat(), "lineas": [{"productoId": a, "cantidad": n} for a, n in lineas],
                                                "cabecera": {"portes": "Pagados", **cabecera}})

    reforma = ofrecer(2, 9, 30, [(esmalte, 60), (papel, 30)], referencia="Reforma nave 2", atencionDe="Jorge Ebro", plazoEntrega="10 días desde que lo confirmen", formaPagoId=formas["efectivo"])
    llamar("POST", f"/presupuestos/{reforma['id']}/enviado")
    segunda = llamar("POST", f"/presupuestos/{reforma['id']}/version")
    llamar("PUT", f"/presupuestos/{segunda['id']}", {"clienteId": clientes[2], "lineas": [{"productoId": esmalte, "cantidad": 80}, {"productoId": papel, "cantidad": 30}],
                                                        "cargos": [{"concepto": "Descuento por toda la obra", "valor": 4, "calculo": "Porcentaje", "esAbono": True, "codigoIva": "IVA21", "destino": "Aparte"}]})
    llamar("POST", f"/presupuestos/{segunda['id']}/enviado")
    pronto = ofrecer(4, 13, 15, [(productos["MENU"], 400)], atencionDe="Intervención", plazoEntrega="Cada lunes del trimestre", referencia="Expte. 131/COM")
    llamar("POST", f"/presupuestos/{pronto['id']}/enviado")
    llamar("PUT", f"/presupuestos/{pronto['id']}/seguimiento", {"notasInternas": "Lo ven en la mesa del jueves; llamar el viernes."})
    llamar("POST", f"/presupuestos/{ofrecer(0, 40, 15, [(productos['CURSO'], 2)])['id']}/enviado")
    caro = ofrecer(3, 20, 30, [(papel, 48)])
    llamar("POST", f"/presupuestos/{caro['id']}/enviado")
    llamar("POST", f"/presupuestos/{caro['id']}/rechazar", {"motivo": "Lo compran más barato en el cash"})
    aceptado = ofrecer(2, 6, 30, [(productos["LIBRO"], 4)], referencia="Biblioteca del taller")
    llamar("POST", f"/presupuestos/{aceptado['id']}/enviado")
    salido = llamar("POST", "/pedidos-venta/desde-presupuesto", {"presupuestoId": aceptado["id"], "fechaEntrega": (HOY + timedelta(days=4)).isoformat(), "referencia": "PC-2310", "confirmar": True})
    paso(f"5 presupuestos más: el {segunda['numeroCompleto']}, uno que caduca pasado mañana, uno caducado, uno rechazado y el {aceptado['numeroCompleto']}, del que ha salido el pedido {salido['numeroCompleto']}")

    # Lo que se acepta por partes: uno con la mitad en un pedido, que espera el resto, y otro del que el cliente ya no quiere lo que falta.
    def pedir(cliente, oferta, cuanto, **cabecera):
        return llamar("POST", "/pedidos-venta", {"clienteId": clientes[cliente], "confirmar": True, "omitirCargosDefecto": True, **cabecera,
                                                  "lineas": [{"presupuestoId": oferta["id"], "lineaPresupuestoId": l["id"], "cantidad": cuanto[l["productoId"]]} for l in oferta["lineas"] if l["productoId"] in cuanto]})

    curso = ofrecer(4, 7, 30, [(productos["LIBRO"], 24), (productos["CURSO"], 3)], referencia="Aula municipal", atencionDe="Biblioteca")
    llamar("POST", f"/presupuestos/{curso['id']}/enviado")
    mitad = pedir(4, curso, {productos["LIBRO"]: 10}, referencia="Aula municipal, 1.ª entrega")
    oficina = ofrecer(2, 8, 30, [(papel, 40), (productos["LIBRO"], 6)], referencia="Oficina técnica")
    llamar("POST", f"/presupuestos/{oficina['id']}/enviado")
    pedir(2, oficina, {papel: 25}, referencia="Oficina técnica")
    llamar("POST", f"/presupuestos/{oficina['id']}/cerrar", {"motivo": "El resto lo compran el año que viene"})
    paso(f"2 presupuestos aceptados en parte: del {curso['numeroCompleto']} falta casi todo (pedido {mitad['numeroCompleto']}) y del {oficina['numeroCompleto']} no se espera nada más")

    # Lo que recibe uno y paga otro: dos librerías piden y reciben cada una lo suyo, y todo se factura a la central. Un reparto ya va en una factura de la
    # central, con lo de cada tienda; otro albarán espera la siguiente y queda un pedido por entregar.
    central = llamar("POST", "/clientes", {"nombre": "Librerías del Bajo Aragón SL", "nifFiscal": "B44182731", "email": "facturas@libreriasbajoaragon.example", "calle": "Calle Mayor 3", "codigoPostal": "44580", "poblacion": "Valderrobres",
                                           "provincia": "Teruel", "formaPagoDefectoId": formas["transferencia30"]})["id"]
    libreria = {}
    for pueblo, calle, cp in [("Calaceite", "Plaza de España 6", "44610"), ("Beceite", "Calle Villanueva 12", "44588")]:
        libreria[pueblo] = llamar("POST", "/clientes", {"nombre": f"Librería {pueblo}", "calle": calle, "codigoPostal": cp, "poblacion": pueblo, "provincia": "Teruel", "facturarAId": central})["id"]

    def repartir(tienda_libros, lineas, entrega=True):
        dia = HOY - timedelta(days=min(1, HOY.day - 1))
        p = llamar("POST", "/pedidos-venta", {"clienteId": libreria[tienda_libros], "fecha": dia.isoformat(), "confirmar": True, "lineas": [{"productoId": a, "cantidad": n} for a, n in lineas]})
        return p if not entrega else llamar("POST", f"/pedidos-venta/{p['id']}/entregar", {"fecha": dia.isoformat(), "lineas": [{"lineaPedidoId": l["id"], "cantidad": l["cantidad"]} for l in p["lineas"]]})

    juntas = [repartir("Calaceite", [(productos["LIBRO"], 3)]), repartir("Beceite", [(productos["LIBRO"], 2), (papel, 1)])]
    de_la_central = llamar("POST", "/albaranes-venta/facturar", {"albaranIds": [a["id"] for a in juntas]})
    espera = repartir("Calaceite", [(papel, 2)])
    repartir("Beceite", [(productos["LIBRO"], 1)], entrega=False)
    paso(f"2 librerías que reciben y su central, que paga: lo de las dos en la factura {de_la_central['numeroCompleto']}, y el albarán {espera['numeroCompleto']} para la siguiente")

    # Fuera de la zona euro: una distribuidora de libros de Miami paga en dólares, con su tarifa, y recibe sus documentos en inglés. En el presupuesto se acordó el cambio, que sigue hasta la factura;
    # un pedido posterior va al de su día.
    # Lo de fuera lleva su propia numeración, sin tener que elegirla cada vez.
    llamar("POST", "/series", {"tipoDocumento": "Factura", "prefijo": "EXP", "nombre": "Facturas de exportación"})
    miami = llamar("POST", "/clientes", {"nombre": "Camino Books Inc", "nifIva": "US591234567", "calle": "1200 Brickell Avenue", "codigoPostal": "33131", "poblacion": "Miami", "pais": "US",
                                         "email": "orders@caminobooks.example", "regimenIva": "Exportacion", "divisa": "USD", "idioma": "en", "incoterm": "FCA", "tarifaId": exportacion, "formaPagoDefectoId": formas["transferencia30"]})["id"]
    llamar("PUT", "/series/asignaciones", {"tipoDocumento": "Factura", "ambito": "Cliente", "terceroId": miami, "prefijo": "EXP"})
    acordado = llamar("POST", "/presupuestos", {"clienteId": miami, "diasValidez": 30, "cambio": 1.08, "lineas": [{"productoId": productos["LIBRO"], "cantidad": 12}, {"productoId": papel, "cantidad": 2}]})
    llamar("POST", f"/presupuestos/{acordado['id']}/enviado")
    embarque = llamar("POST", "/pedidos-venta/desde-presupuesto", {"presupuestoId": acordado["id"], "referencia": "PO-7741", "confirmar": True})
    embarque = llamar("GET", f"/pedidos-venta/{embarque['id']}")
    salida = llamar("POST", f"/pedidos-venta/{embarque['id']}/entregar", {"lineas": [{"lineaPedidoId": l["id"], "cantidad": l["cantidad"]} for l in embarque["lineas"]]})
    en_dolares = llamar("POST", "/albaranes-venta/facturar", {"albaranIds": [salida["id"]]})
    cobro = llamar("POST", "/cobros", {"facturaId": en_dolares["id"], "importe": 0, "importeDivisa": 200, "metodo": "Transferencia"})["movimientos"][0]
    siguiente = llamar("POST", "/pedidos-venta", {"clienteId": miami, "confirmar": True, "referencia": "PO-7802", "lineas": [{"productoId": productos["LIBRO"], "cantidad": 6}]})
    paso(f"un cliente de Miami que paga en dólares y recibe todo en inglés: la factura {en_dolares['numeroCompleto']}, de {en_dolares['enDivisa']['total']:.2f} USD al cambio acordado y cobrada en parte (200 USD, con {cobro['diferenciaCambio']:.2f} € de diferencia de cambio), y el pedido {siguiente['numeroCompleto']} al de su día")

    # 11) Facturas periódicas: las del mes que viene salen solas; el alquiler espera a que alguien la emita, y de las cuotas
    #     quedan dos sin facturar.
    print("Facturación periódica")
    dia_del_mes = lambda meses, dia: f"{anio + (mes_actual - 1 + meses) // 12}-{(mes_actual - 1 + meses) % 12 + 1:02d}-{dia:02d}"
    try:
        llamar("POST", "/facturas-recurrentes", {
            "nombre": "Mantenimiento mensual · Talleres Ebro",
            "clienteId": clientes[2],
            "periodicidad": "Mensual",
            "primeraEmision": dia_del_mes(1, 1),
            "periodo": "Corriente",
            "revision": "Porcentaje", "revisionPorcentaje": 2.5, "proximaRevision": f"{anio + 1}-07-01",
            "enviarPorCorreo": True,
            "lineas": [{"descripcion": "Mantenimiento de {mes} de {año}", "cantidad": 1, "precioUnitario": 150, "codigoIva": "IVA21"}],
        })
        # El papel de cada mes va según tarifa: cada factura lleva el precio que toque ese día.
        llamar("POST", "/facturas-recurrentes", {
            "nombre": "Papel de cada mes · Talleres Ebro",
            "clienteId": clientes[2],
            "periodicidad": "Mensual",
            "primeraEmision": dia_del_mes(1, 5),
            "lineas": [{"productoId": papel, "cantidad": 10, "segunTarifa": True}],
        })
        llamar("POST", "/facturas-recurrentes", {
            "nombre": "Alquiler de la nave pequeña",
            "clienteId": clientes[0],
            "periodicidad": "Trimestral",
            "primeraEmision": dia_del_mes(0, 1),
            "periodo": "DesdeLaFecha",
            "emisionAutomatica": False,
            "revision": "Avisar", "proximaRevision": f"{anio + 1}-01-01",
            "cabecera": {"referencia": "Contrato de {año}", "observaciones": "Renta del {desde} al {hasta}."},
            "lineas": [{"descripcion": "Alquiler de la nave pequeña, del {desde} al {hasta}", "cantidad": 3, "precioUnitario": 420, "codigoIva": "IVA21"},
                       {"descripcion": "Agua y luz", "cantidad": 3, "precioUnitario": 35, "codigoIva": "IVA21"}],
        })
        cuota = llamar("POST", "/facturas-recurrentes", {
            "nombre": "Etiquetadora a plazos",
            "clienteId": clientes[1],
            "periodicidad": "Mensual",
            "primeraEmision": dia_del_mes(-2, 1),
            "maximoFacturas": 12,
            "emisionAutomatica": False,
            "lineas": [{"descripcion": "Etiquetadora: cuota {n} de {total}", "cantidad": 1, "precioUnitario": 90, "codigoIva": "IVA21"}],
        })
        llamar("POST", f"/facturas-recurrentes/{cuota['id']}/emitir", {})
        paso("4 facturas periódicas: una con precio fijo, otra según tarifa, un alquiler por emitir y unas cuotas con dos meses sin facturar")
    except RuntimeError as e:
        paso(f"omitida ({e})")

    print("Puesto de venta")
    # El precio lo pone la tarifa y se paga con lo que sume: por eso antes se pide cuánto es.
    # Se vende en la caja de la tienda, que se abre, se cuenta y se cierra; la de la feria se cierra a ciegas y aún no se ha abierto.
    caja = llamar("POST", "/cajas", {"codigo": "01", "nombre": "Tienda", "almacenId": tienda, "fondoHabitual": 100, "efectivoMaximo": 400})["id"]
    llamar("POST", "/series", {"tipoDocumento": "Ticket", "prefijo": "TF", "nombre": "Tickets de la feria", "seElige": False})
    llamar("POST", "/cajas", {"codigo": "02", "nombre": "Feria", "serieTickets": "TF", "fondoHabitual": 50, "metodos": ["Efectivo", "Tarjeta"], "arqueoCiego": True})
    llamar("POST", f"/cajas/{caja}/abrir", {"fondo": 100})

    llamar("POST", "/inventario/entrada", {"productoId": papel, "almacenId": tienda, "cantidad": 24, "costeUnitario": 3.1, "motivo": "Papel para la tienda"})

    def en_caja(lineas, metodos, **mas):
        mas["cajaId"] = caja
        total = llamar("POST", "/tickets/prever", {"lineas": lineas, **mas})["total"]
        cobros = [{"metodo": metodo, "importe": importe if importe else round(total - sum(i or 0 for _, i in metodos), 2)} for metodo, importe in metodos]
        if cobros and cobros[-1]["metodo"] == "Efectivo":
            cobros[-1]["entregado"] = (int(cobros[-1]["importe"] / 5) + 1) * 5
        return llamar("POST", "/tickets", {"lineas": lineas, "cobros": cobros, **mas})
    compra = en_caja([{"productoId": zumo, "cantidad": 2}, {"productoId": papel, "cantidad": 1}], [("Efectivo", None)])
    # Quien lo compró vuelve a por la factura, y luego devuelve una botella: sale el abono del ticket y otra factura que descuenta lo mismo.
    a_nombre = llamar("POST", "/tickets/canje", {"ticketIds": [compra["id"]], "clienteId": clientes[1]})
    vuelta = llamar("POST", "/tickets/devolucion", {"lineas": [{"facturaId": compra["id"], "lineaFacturaId": compra["lineas"][0]["id"], "cantidad": 1}],
                                                    "motivoId": causas["NOQUIERE"], "metodo": "Efectivo", "cajaId": caja, "almacenId": tienda})
    en_caja([{"productoId": productos["LIBRO"], "cantidad": 2}, {"descripcion": "Papel de regalo", "cantidad": 2, "precioConIva": 1.5, "codigoIva": "IVA21"}], [("Tarjeta", 30), ("Efectivo", None)])
    fiado = en_caja([{"productoId": zumo, "cantidad": 3}], [], clienteId=clientes[3])
    en_factura = en_caja([{"productoId": papel, "cantidad": 2}], [("Tarjeta", None)], clienteId=clientes[1], completa=True)
    llamar("POST", f"/cajas/{caja}/turno/apuntes", {"tipo": "Salida", "motivo": "Compra", "importe": 6.4, "concepto": "Bolsas"})
    # Faltan dos euros al contar. Se deja el fondo de siempre y se vuelve a abrir.
    cobradas_en_caja = llamar("GET", f"/cajas/{caja}/turno")["formas"]
    contado = [{"metodo": f["metodo"], "importe": round(f["esperado"] - (2 if f["metodo"] == "Efectivo" else 0), 2)} for f in cobradas_en_caja]
    llamar("POST", f"/cajas/{caja}/cerrar", {"contado": contado, "fondoFinal": 100, "nota": "Falta un cambio mal dado"})
    llamar("POST", f"/cajas/{caja}/abrir", {"fondo": 100})
    en_caja([{"productoId": zumo, "cantidad": 1}], [("Efectivo", None)])
    un_libro = [{"productoId": productos["LIBRO"], "descripcion": "Libro técnico", "cantidad": 1}]
    llamar("POST", "/tickets/aparcados", {"nombre": "La del carrito azul", "total": llamar("POST", "/tickets/prever", {"lineas": un_libro})["total"], "lineas": un_libro})
    paso(f"5 ventas de mostrador: en efectivo, con tarjeta y efectivo, el {fiado['numeroCompleto']} que el bar deja a deber y la factura {en_factura['numeroCompleto']}; y un ticket a medias")
    paso(f"El ticket {compra['numeroCompleto']} se cambia por la factura {a_nombre['numeroCompleto']} y se devuelve una botella: {vuelta['abonos'][0]['numero']} y {vuelta['facturas'][0]['numero']}")
    paso("2 cajas: la de la tienda, con un cierre al que le faltan 2 € y abierta otra vez, y la de la feria, que se cierra a ciegas")

    # Buzón de facturas: una electrónica de la distribuidora, que cita su albarán y no descuenta lo devuelto ni respeta el precio de los libros; la de la luz, en PDF; la de un proveedor
    # que todavía no tiene ficha; y una que no era para la empresa, rechazada.
    def recibir(nombre, contenido):
        return llamar("POST", "/recepcion/facturas", {"nombreArchivo": nombre, "contenidoBase64": en_base64(contenido)})
    del_albaran = [("Zumo de naranja 1 l", None, 60, 1.35, 10), ("Libro técnico", "9788412345674", 9, 24.8, 4), ("Portes", None, 1, 12.5, 21)]
    impuestos = [(tipo, base, round(base * tipo / 100 + 1e-9, 2)) for _, _, n, precio, tipo in del_albaran for base in [round(n * precio, 2)]]
    base, cuota = round(sum(b for _, b, _ in impuestos), 2), round(sum(c for _, _, c in impuestos), 2)
    recibir("FA-26-3311.xml", (
        f"<Invoice><ID>FA-26/3311</ID><IssueDate>{HOY.isoformat()}</IssueDate><DueDate>{(HOY + timedelta(days=30)).isoformat()}</DueDate><DocumentCurrencyCode>EUR</DocumentCurrencyCode>"
        "<DespatchDocumentReference><ID>ALB-21644</ID></DespatchDocumentReference>"
        "<AccountingSupplierParty><Party><PostalAddress><StreetName>Camí de l'Alter 8</StreetName><CityName>Catarroja</CityName><PostalZone>46470</PostalZone><CountrySubentity>Valencia</CountrySubentity>"
        "<Country><IdentificationCode>ES</IdentificationCode></Country></PostalAddress><PartyTaxScheme><CompanyID>ESB46444444</CompanyID></PartyTaxScheme>"
        "<PartyLegalEntity><RegistrationName>Distribuciones Gráficas Albufera SL</RegistrationName></PartyLegalEntity></Party></AccountingSupplierParty>"
        "<AccountingCustomerParty><Party><PartyTaxScheme><CompanyID>ESB44531218</CompanyID></PartyTaxScheme></Party></AccountingCustomerParty><TaxTotal>"
        + "".join(f"<TaxSubtotal><TaxableAmount>{b}</TaxableAmount><TaxAmount>{c}</TaxAmount><TaxCategory><Percent>{t}</Percent></TaxCategory></TaxSubtotal>" for t, b, c in impuestos)
        + f"</TaxTotal><LegalMonetaryTotal><TaxExclusiveAmount>{base}</TaxExclusiveAmount><TaxInclusiveAmount>{round(base + cuota, 2)}</TaxInclusiveAmount><PayableAmount>{round(base + cuota, 2)}</PayableAmount></LegalMonetaryTotal>"
        + "".join(
            f"<InvoiceLine><InvoicedQuantity>{n}</InvoicedQuantity><LineExtensionAmount>{round(n * precio, 2)}</LineExtensionAmount><Item><Name>{nombre}</Name>"
            + (f"<StandardItemIdentification><ID>{ean}</ID></StandardItemIdentification>" if ean else "")
            + f"<ClassifiedTaxCategory><Percent>{tipo}</Percent></ClassifiedTaxCategory></Item><Price><PriceAmount>{precio}</PriceAmount></Price></InvoiceLine>" for nombre, ean, n, precio, tipo in del_albaran)
        + "</Invoice>").encode())
    dia = lambda d: d.strftime("%d/%m/%Y")
    recibir("Factura luz 0911827.pdf", pdf_de([
        (50, 60, 16, "Eléctrica del Turia SA"), (50, 78, 9, "Avenida de Aragón 30, 46021 Valencia"), (50, 90, 9, "NIF A46111118"),
        (340, 60, 11, "FACTURA DE ELECTRICIDAD"), (340, 78, 9, "Factura nº: 26-0911827"), (340, 90, 9, f"Fecha de factura: {dia(HOY - timedelta(days=3))}"), (340, 102, 9, f"Fecha de vencimiento: {dia(HOY + timedelta(days=12))}"),
        (340, 134, 9, "Estudio Demo Core Evolution SL"), (340, 146, 9, "NIF B44531218"),
        (50, 200, 9, "Concepto"), (480, 200, 9, "Importe"),
        (50, 218, 9, "Potencia contratada, 30 días"), (480, 218, 9, "48,60 €"), (50, 232, 9, "Energía consumida, 1.214 kWh"), (480, 232, 9, "182,10 €"), (50, 246, 9, "Alquiler del contador"), (480, 246, 9, "1,30 €"),
        (320, 290, 9, "Base imponible"), (480, 290, 9, "232,00 €"), (320, 304, 9, "IVA 21 %"), (480, 304, 9, "48,72 €"), (320, 322, 11, "Total factura"), (480, 322, 11, "280,72 €"),
        (50, 380, 9, "Forma de pago: domiciliación bancaria")]))
    recibir("Factura 418 carretillas.pdf", pdf_de([
        (50, 60, 16, "Carretillas y Elevadores Levante SL"), (50, 78, 9, "Polígono Fuente del Jarro, calle 7, nave 12"), (50, 90, 9, "46988 Paterna (Valencia)"), (50, 102, 9, "CIF: B46551040"), (50, 114, 9, "Tel. 961 340 228 · taller@elevadoreslevante.example"),
        (380, 60, 14, "FACTURA"), (380, 80, 9, "Número: 2026/418"), (380, 92, 9, f"Fecha: {dia(HOY - timedelta(days=1))}"),
        (50, 160, 9, "Cliente: Estudio Demo Core Evolution SL"), (50, 172, 9, "CIF: B44531218"),
        (50, 215, 9, "Descripción"), (330, 215, 9, "Cantidad"), (400, 215, 9, "Precio"), (480, 215, 9, "Importe"),
        (50, 232, 9, "Revisión anual de la carretilla elevadora"), (340, 232, 9, "1"), (400, 232, 9, "145,00"), (480, 232, 9, "145,00"),
        (50, 246, 9, "Batería de tracción 24 V"), (340, 246, 9, "2"), (400, 246, 9, "310,50"), (480, 246, 9, "621,00"),
        (50, 300, 9, "Base imponible"), (180, 300, 9, "766,00"), (50, 314, 9, "IVA 21 %"), (180, 314, 9, "160,86"), (50, 332, 11, "TOTAL"), (180, 332, 11, "926,86 €"),
        (50, 380, 9, "Transferencia a la cuenta ES91 2100 0418 4502 0005 1332")]))
    ajena = recibir("Factura 9120.pdf", pdf_de([
        (50, 60, 16, "Papelería Turia SL"), (50, 78, 9, "NIF A11111119"), (380, 60, 14, "FACTURA"), (380, 80, 9, "Número: 9120-26"), (380, 92, 9, f"Fecha: {dia(HOY - timedelta(days=5))}"),
        (50, 140, 9, "Cliente: Hotel Mirador del Cabo SA"), (50, 152, 9, "NIF A28123453"), (50, 200, 9, "Rollos de papel térmico"), (480, 200, 9, "36,00"),
        (50, 250, 9, "Base imponible"), (180, 250, 9, "36,00"), (50, 264, 9, "IVA 21 %"), (180, 264, 9, "7,56"), (50, 282, 11, "TOTAL"), (180, 282, 11, "43,56 €")]))
    llamar("POST", f"/recepcion/facturas/{ajena['id']}/rechazar", {"motivo": "Factura de otro cliente"})
    paso("buzón de facturas: 3 por registrar (una electrónica con su albarán, una en PDF y la de un proveedor sin ficha) y una rechazada")

    # Aprobaciones: al final, para que las reglas no detengan lo anterior. La compradora hace los documentos, el responsable de
    # administración da la primera firma y la de gerencia queda esperando a la cuenta de la demo.
    print("Aprobaciones")
    miembros = {}
    for clave, (correo, nombre, rol, permisos) in EQUIPO.items():
        codigo = llamar("POST", "/roles", {"nombre": rol, "permisos": permisos})["codigo"]
        invitado = llamar("POST", "/usuarios/invitar", {"email": correo, "nombre": nombre, "rol": codigo})
        llamar("POST", "/auth/restablecer", {"token": invitado["enlaceContrasena"], "nuevaContrasena": PASS}, auth=False)
        miembros[clave] = invitado["usuarioId"]
    gerencia = {"nombre": "Gerencia", "aprobadores": [login["usuario"]["id"]]}
    llamar("PUT", "/aprobaciones/reglas", {"tipoDocumento": "Pedido", "activa": True, "niveles": [
        {"desde": 2500, "nombre": "Administración", "aprobadores": [miembros["administracion"]]}, {"desde": 10000, **gerencia}]})
    llamar("PUT", "/aprobaciones/reglas", {"tipoDocumento": "SolicitudCompra", "activa": True, "niveles": [
        {"desde": 1000, "nombre": "Administración", "aprobadores": [miembros["administracion"]]}]})
    llamar("PUT", "/aprobaciones/reglas", {"tipoDocumento": "Gasto", "activa": True, "niveles": [{"desde": 3000, **gerencia}]})
    llamar("PUT", "/aprobaciones/reglas", {"tipoDocumento": "Factura", "activa": True, "niveles": [{"desde": 25000}]})
    dueno = _token

    def entrar(clave):
        global _token
        _token = llamar("POST", "/auth/login", {"email": EQUIPO[clave][0], "contrasena": PASS}, auth=False)["token"]
        _token = llamar("POST", f"/empresas/{emp['id']}/seleccionar")["token"]
    entrar("compras")
    campana = llamar("POST", "/compras/pedidos", {"confirmar": True, "proveedorId": proveedores["distribuidora"], "referencia": "Campaña escolar", "lineas": [
        {"productoId": productos["LIBRO"], "descripcion": "Libro técnico", "cantidad": 800, "precioUnitario": 14}]})
    llamar("POST", "/compras/pedidos", {"confirmar": True, "proveedorId": proveedores["papeleria"], "lineas": [
        {"productoId": papel, "descripcion": "Papel A4 80 g", "cantidad": 900, "precioUnitario": 3.4}]})
    llamar("POST", "/compras/facturas", {"proveedorTexto": "Talleres Huerta Sur SL", "proveedorNif": "B46204178", "numeroFacturaProveedor": "T-0402", "concepto": "Reparación de la cámara frigorífica",
        "lineas": [{"descripcion": "Sustitución del compresor", "cantidad": 1, "precioUnitario": 3150, "codigoIva": "IVA21"}]})
    entrar("administracion")
    pendiente = next(s for s in llamar("GET", "/aprobaciones/solicitudes?porFirmar=true") if s["documentoId"] == campana["id"])
    llamar("POST", f"/aprobaciones/solicitudes/{pendiente['id']}/aprobar", {"comentario": "Dentro del presupuesto de la campaña."})

    # Solicitudes de compra: el almacén solicita y compras aprueba y pide. La de más de 1.000 € espera la firma de administración.
    def solicitar(lineas, enviar=True, **mas):
        return llamar("POST", "/compras/solicitudes", {"lineas": lineas, "enviar": enviar, **mas})
    entrar("almacen")
    consumibles = solicitar([{"productoId": papel, "descripcion": "Papel A4 80 g", "cantidad": 6, "unidad": "caja"}, {"productoId": film, "descripcion": "Film estirable 500 mm", "cantidad": 24},
                             {"descripcion": "Etiquetas térmicas 100 × 150", "cantidad": 10, "unidad": "rollo", "precioEstimado": 7.8, "proveedorTexto": "Etiquetas Levante SL"}],
                            fechaNecesaria=(HOY + timedelta(days=10)).isoformat(), centroCosteId=centros["ADM"], justificacion="Consumibles de expedición")
    guantes = solicitar([{"descripcion": "Guantes de protección, talla 9", "cantidad": 40, "unidad": "par", "precioEstimado": 2.35, "proveedorTexto": "Protección Laboral Turia SL"},
                         {"descripcion": "Chaleco reflectante", "cantidad": 8, "precioEstimado": 6.9, "proveedorTexto": "Protección Laboral Turia SL"}],
                        urgente=True, fechaNecesaria=(HOY + timedelta(days=4)).isoformat(), justificacion="Reposición de los equipos de protección individual")
    transpaleta = solicitar([{"descripcion": "Transpaleta eléctrica de 1.500 kg", "cantidad": 1, "precioEstimado": 1850, "proveedorTexto": "Elevación Huerta SL"}],
                            fechaNecesaria=(HOY + timedelta(days=30)).isoformat(), justificacion="Sustitución de la transpaleta averiada", notas="Presupuesto de reparación: 1.120 €.")
    sillas = solicitar([{"descripcion": "Silla de oficina", "cantidad": 2, "precioEstimado": 180}], centroCosteId=centros["ADM"])
    solicitar([{"descripcion": "Báscula de suelo de 600 kg", "cantidad": 1}], enviar=False, justificacion="Control de peso en la recepción")
    entrar("compras")
    for s in (consumibles, guantes):
        llamar("POST", f"/compras/solicitudes/{s['id']}/aprobar", {})
    llamar("POST", f"/compras/solicitudes/{sillas['id']}/rechazar", {"motivo": "Hay dos sillas disponibles en la sala de juntas"})
    pedido = llamar("POST", "/compras/solicitudes/pedidos", {"confirmar": True, "lineas": [{"lineaId": consumibles["lineas"][0]["id"]}]})[0]

    # Peticiones de oferta: una con tres ofertas por comparar, en euros y en dólares; otra con lo solicitado, a la espera; y otra adjudicada a dos proveedores.
    def pedir_oferta(asunto, lineas, invitados, dias, **mas):
        peticion = llamar("POST", "/compras/peticiones-oferta", {"asunto": asunto, "lineas": lineas, "proveedores": invitados, "fecha": (HOY - timedelta(days=dias)).isoformat(), **mas})
        return llamar("POST", f"/compras/peticiones-oferta/{peticion['id']}/marcar-enviada", {"via": "Email"})

    def ofertar(peticion, n, precios, vale, dias, **mas):
        """Los precios, en el orden de las líneas; None = no la oferta."""
        return llamar("PUT", f"/compras/peticiones-oferta/{peticion['id']}/proveedores/{peticion['ofertas'][n]['id']}/oferta", {
            "fecha": (HOY - timedelta(days=dias)).isoformat(), "validaHasta": (HOY + timedelta(days=vale)).isoformat(),
            "precios": [{"lineaId": l["id"], **x} for l, x in zip(peticion["lineas"], precios) if x], **mas})
    envases = pedir_oferta("Envases y embalaje, primer semestre", [
        {"productoId": film, "cantidad": 1200, "especificaciones": "Manual, 23 micras, mandril de 50 mm"}, {"productoId": bandeja, "cantidad": 40000},
        {"descripcion": "Caja de cartón 400 × 300 × 200", "cantidad": 2500, "precioReferencia": 0.64, "especificaciones": "Canal doble, sin impresión"}],
        [{"proveedorId": proveedores["papeleria"]}, {"proveedorId": proveedores["distribuidora"]}, {"proveedorId": boston}, {"nombre": "Envases del Júcar SL", "email": "comercial@envasesjucar.example"}], 8,
        fechaLimite=(HOY + timedelta(days=3)).isoformat(), fechaNecesaria=(HOY + timedelta(days=25)).isoformat(), observaciones="Entregas parciales a convenir.")
    ofertar(envases, 0, [{"precio": 6.2, "descuento": 5}, {"precio": 0.048}, {"precio": 0.66}], 30, 4, referencia="PT-1187", plazoDias=3)
    ofertar(envases, 1, [{"precio": 5.95}, None, {"precio": 0.59, "cantidadMinima": 2000}], 15, 3, referencia="OF-26/0342", plazoDias=5, portes=45)
    ofertar(envases, 2, [{"precio": 5.4, "cantidadMinima": 1000}, {"precio": 0.049}, None], 45, 2, referencia="Q-3512", divisa="USD", plazoDias=35, incoterm="FOB", portes=480)
    llamar("POST", f"/compras/peticiones-oferta/{envases['id']}/proveedores/{envases['ofertas'][3]['id']}/declinar", {"motivo": "Sin capacidad de fabricación hasta marzo"})
    proteccion = pedir_oferta("Equipos de protección individual", [{"lineaSolicitudId": l["id"], "cantidad": l["cantidad"]} for l in guantes["lineas"]],
                              [{"nombre": "Protección Laboral Turia SL", "email": "ventas@proteccionturia.example"}, {"nombre": "Suministros Industriales Albal SL", "email": "ofertas@suministrosalbal.example"}], 0,
                              fechaLimite=(HOY + timedelta(days=2)).isoformat())
    oficina = pedir_oferta("Material de oficina", [{"productoId": papel, "descripcion": "Papel A4 80 g", "cantidad": 40}, {"descripcion": "Archivador A4, lomo ancho", "cantidad": 150, "precioReferencia": 2.1}],
                           [{"proveedorId": proveedores["papeleria"]}, {"proveedorId": proveedores["distribuidora"]}], 12)
    ofertar(oficina, 0, [{"precio": 14.2}, {"precio": 2.05}], 20, 9, referencia="PT-1164", plazoDias=2)
    ofertar(oficina, 1, [{"precio": 14.75}, {"precio": 1.78}], 20, 8, referencia="OF-26/0317", plazoDias=1)
    adjudicados = llamar("POST", f"/compras/peticiones-oferta/{oficina['id']}/adjudicar", {"confirmar": True, "guardarPrecios": True, "lineas": [
        {"lineaId": oficina["lineas"][i]["id"], "ofertaId": oficina["ofertas"][i]["id"]} for i in (0, 1)]})
    _token = dueno
    paso("4 reglas: pedidos de compra desde 2.500 € (dos firmas desde 10.000 €), solicitudes de compra desde 1.000 €, facturas de compra desde 3.000 € y facturas de venta desde 25.000 €")
    paso(f"4 documentos por aprobar; el {campana['numeroCompleto']}, ya con la firma de administración")
    paso(f"5 solicitudes de compra: la {consumibles['numero']} pedida en parte con el {pedido['numero']}, la {guantes['numero']} por pedir, la {transpaleta['numero']} pendiente de firma, una rechazada y otra en borrador")
    paso(f"3 peticiones de oferta: la {envases['numero']} con tres ofertas por comparar, la {proteccion['numero']} a la espera de respuesta y la {oficina['numero']} adjudicada con el {' y el '.join(x['numero'] for x in adjudicados)}")

    # Remesas de adeudos: una cobrada con las comisiones que factura el banco y un adeudo devuelto con sus gastos, otra al descuento ya anticipada y otra por presentar.
    print("Remesas de adeudos")
    cuentas = {c["alias"]: c["id"] for c in llamar("GET", "/tesoreria/cuentas-bancarias")}
    operativa = cuentas["Sabadell operativa"]
    hace = lambda dias: (HOY - timedelta(days=dias)).isoformat()
    entidad = llamar("POST", "/proveedores", {"nombre": "Banco de Sabadell SA", "nifFiscal": "A08000143", "esAcreedor": True, "tipoAcreedor": "Financiera", "poblacion": "Alicante", "provincia": "Alicante"})
    llamar("PUT", f"/tesoreria/cuentas-bancarias/{operativa}", {"acreedorId": entidad["id"]})
    domiciliados = []
    for sujeto, forma, dias, base in [(0, "recibo30", 45, 840), (0, "recibo30", 44, 1260), (2, "recibo30", 43, 2150), (0, "recibo30", 12, 975), (2, "recibo306090", 10, 3600), (0, "recibo30", 3, 615)]:
        f = llamar("POST", "/facturas", {"clienteId": clientes[sujeto], "formaPagoId": formas[forma], "fechaEmision": hace(dias), "lineas": [
            {"descripcion": "Mantenimiento de equipos" if sujeto else "Soporte de aplicaciones", "cantidad": 1, "precioUnitario": base, "codigoIva": "IVA21"}]})
        domiciliados.append(f["id"])
    def remesar(facturas, esquema, modalidad="Cobro", cargo=None, plazos=1):
        return llamar("POST", "/tesoreria/remesa", {"vencimientos": [{"tipo": "Factura", "documentoId": f, "numero": n + 1} for f in facturas for n in range(plazos)],
                                                    "esquema": esquema, "modalidad": modalidad, "cuentaBancariaId": operativa, "fechaCobro": cargo})
    cobrada = remesar(domiciliados[:2], "Core", cargo=hace(8))
    llamar("POST", f"/tesoreria/remesas/{cobrada['remesaId']}/presentar", {"fecha": hace(12)})
    propuesta = llamar("GET", f"/tesoreria/remesas/{cobrada['remesaId']}/propuesta?tipo=Cobro&fecha={hace(0)}")
    detalle = llamar("POST", f"/tesoreria/remesas/{cobrada['remesaId']}/cobrar", {"hasta": hace(0), "gastos": {"comisiones": propuesta["comisiones"], "iva": propuesta["iva"], "numeroFactura": "LIQ-2026/11873"}})
    llamar("POST", "/tesoreria/remesas/devoluciones", {"adeudos": [{"lineaId": detalle["lineas"][0]["id"], "codigo": "AM04", "gastos": 7.26}], "fecha": hace(4), "iva": 1.26, "numeroFactura": "DEV-2026/00412", "repercutir": True})
    anticipada = remesar([domiciliados[4]], "B2B", "Descuento", plazos=3)
    propuesta = llamar("GET", f"/tesoreria/remesas/{anticipada['remesaId']}/propuesta?tipo=Anticipo&fecha={hace(5)}")
    llamar("POST", f"/tesoreria/remesas/{anticipada['remesaId']}/presentar", {"fecha": hace(6)})
    llamar("POST", f"/tesoreria/remesas/{anticipada['remesaId']}/anticipar", {"fecha": hace(5), "intereses": propuesta["intereses"], "comisiones": propuesta["comisiones"]})
    preparada = remesar([domiciliados[3]], "Core")
    paso(f"remesa {cobrada['numero']} cobrada, con un adeudo devuelto y sus gastos reclamados; remesa {anticipada['numero']} al descuento, anticipada; y remesa {preparada['numero']} por presentar")

    # Remesas de pagos: una de transferencias pagada, con la que rechazó el banco, y otra de confirming que hizo administración y espera la firma de gerencia.
    print("Remesas de pagos")
    llamar("PUT", "/aprobaciones/reglas", {"tipoDocumento": "RemesaPago", "activa": True, "niveles": [{"desde": 4000, **gerencia}]})
    def por_pagar(quien, numero, concepto, dias, base, cuenta, iva="IVA21"):
        f = llamar("POST", "/compras/facturas", {"proveedorId": proveedores[quien], "numeroFacturaProveedor": numero, "concepto": concepto, "fechaFactura": hace(dias), "fecha": hace(dias),
                                                 "lineas": [{"descripcion": concepto, "cantidad": 1, "precioUnitario": base, "codigoIva": iva, "cuenta": cuenta}]})
        return {"tipo": "Gasto", "documentoId": f["id"], "numero": 1}
    transferidas = llamar("POST", "/tesoreria/remesas-pago", {"formato": "Transferencia", "fecha": hace(0), "cuentaBancariaId": cuentas["CaixaBank pagos"], "agrupar": True, "notas": "Pagos de la semana", "vencimientos": [
        por_pagar("papeleria", "2301-26", "Archivadores y carpetas", 36, 284.5, "602"), por_pagar("papeleria", "2318-26", "Consumibles de impresión", 34, 412, "602"),
        por_pagar("distribuidora", "DG-0911", "Impresión de catálogos", 35, 890, "627")]})["remesa"]
    ruta = f"/tesoreria/remesas-pago/{transferidas['id']}"
    llamar("POST", f"{ruta}/presentar", {"fecha": hace(0)})
    propuesta = llamar("GET", f"{ruta}/propuesta")
    pagada = llamar("POST", f"{ruta}/pagar", {"hasta": hace(0), "gastos": {"comisiones": propuesta["comisiones"], "iva": 0}})
    devuelta = next(l for l in pagada["lineas"] if l["referencia"] == "DG-0911")
    llamar("POST", "/tesoreria/remesas-pago/rechazos", {"pagos": [{"lineaId": devuelta["id"], "codigo": "AC04", "gastos": 0}], "fecha": hace(0)})
    recambios = [por_pagar("muller", "RE-26-4471", "Recambios de la línea de envasado", 9, 2480, "602", None), por_pagar("muller", "RE-26-4502", "Rodamientos y correas", 5, 1985, "602", None)]
    entrar("administracion")
    por_firmar = llamar("POST", "/tesoreria/remesas-pago", {"formato": "Confirming", "cuentaBancariaId": operativa, "agrupar": False, "vencimientos": recambios})["remesa"]
    _token = dueno
    paso(f"remesa {transferidas['numero']} pagada, con una transferencia rechazada por el banco, y remesa {por_firmar['numero']} de confirming, pendiente de la firma de gerencia")

    # Tesorería: un cobro y un pago de varios vencimientos a la vez, un traspaso entre cuentas, unos intereses y un cobro anulado.
    print("Tesorería")
    pagos, poliza = cuentas["CaixaBank pagos"], cuentas["Póliza Ibercaja"]
    def saldar(sentido, medio, cuenta, dias, cuantos=2, **mas):
        # Los del tercero que más tiene pendientes en euros y sin remesa.
        por_tercero = {}
        for l in llamar("GET", f"/tesoreria/cartera?sentido={sentido}")["lineas"]:
            if l["divisa"] == "EUR" and not l["remesa"] and l["pendiente"] > 0 and l["terceroId"] and l["emision"] <= hace(dias):
                por_tercero.setdefault(l["terceroId"], []).append(l)
        if not por_tercero:
            return None
        suyos = max(por_tercero.values(), key=len)[:cuantos]
        return llamar("POST", "/tesoreria/operaciones", {"tipo": sentido, "fecha": hace(dias), "cuentaBancariaId": cuenta, "medio": medio,
            "partidas": [{"tipo": l["tipo"], "documentoId": l["documentoId"], "vencimiento": l["vencimiento"], "importe": l["pendiente"]} for l in suyos], **mas})
    cobrado = saldar("Cobro", "Transferencia", operativa, 1, referencia="TRF 0088412", conceptos=[{"concepto": "ComisionBancaria", "importe": 1.2}])
    pagado = saldar("Pago", "Transferencia", pagos, 1, referencia="Pago semanal", conceptos=[{"concepto": "ComisionBancaria", "importe": 0.6}])
    por_error = saldar("Cobro", "Transferencia", operativa, 0, cuantos=1, referencia="TRF 0088530")
    if por_error:
        llamar("POST", f"/tesoreria/operaciones/{por_error['id']}/anular", {"motivo": "El ingreso era de otro cliente"})
    traspaso = llamar("POST", "/tesoreria/operaciones", {"tipo": "Traspaso", "fecha": hace(3), "cuentaBancariaId": operativa, "destinoCuentaId": pagos, "importe": 6000, "medio": "Transferencia",
                                                          "notas": "Provisión para los pagos de fin de mes", "conceptos": [{"concepto": "ComisionBancaria", "importe": 0.45}]})
    llamar("POST", "/tesoreria/operaciones", {"tipo": "Apunte", "fecha": hace(2), "cuentaBancariaId": poliza, "referencia": "Liquidación trimestral",
                                              "conceptos": [{"concepto": "InteresesDeudores", "importe": 86.4}, {"concepto": "ComisionBancaria", "importe": 37.5, "descripcion": "Comisión de no dispuesto"}]})
    paso(f"cobro {cobrado['numero']} de {len(cobrado['partidas'])} vencimientos, pago {pagado['numero']} de {len(pagado['partidas'])}, traspaso {traspaso['numero']}, intereses de la póliza y un cobro anulado")

    # Pagarés y cheques: recibidos en cartera, uno vencido, uno renovado con intereses, un cheque ingresado y un pagaré devuelto con sus gastos; y dos emitidos a un proveedor, uno entregado.
    print("Pagarés y cheques")
    dentro = lambda dias: (HOY + timedelta(days=dias)).isoformat()
    def vendida(cual, dias, base):
        f = llamar("POST", "/facturas", {"clienteId": clientes[cual], "formaPagoId": formas["transferencia30"], "fechaEmision": hace(dias), "lineas": [
            {"descripcion": "Suministro de equipos", "cantidad": 1, "precioUnitario": base, "codigoIva": "IVA21"}]})
        return {"tipo": "Factura", "documentoId": f["id"], "numero": 1}
    def documentar(sentido, vencimientos, fecha, cuenta, *documentos, **mas):
        return llamar("POST", "/tesoreria/efectos", {"sentido": sentido, "vencimientos": vencimientos, "fecha": fecha, "cuentaBancariaId": cuenta, "efectos": [
            {"clase": clase, "numero": numero, "vencimiento": vence, "importe": importe, **mas} for clase, numero, vence, importe in documentos]})
    documentar("Cobro", [vendida(1, 6, 1840), vendida(1, 5, 920)], hace(2), operativa, ("Pagare", "8200123", dentro(43), None), entidad="Cajamar")
    documentar("Cobro", [vendida(1, 55, 640)], hace(50), operativa, ("Pagare", "8200098", hace(3), None), entidad="Cajamar")
    aplazado = documentar("Cobro", [vendida(3, 40, 1500)], hace(35), operativa, ("Pagare", "7711040", dentro(2), None), entidad="Ibercaja")[0]
    renovados = llamar("POST", "/tesoreria/efectos/renovar", {"efectos": [aplazado["id"]], "intereses": 25, "nuevos": [
        {"clase": "Pagare", "numero": "7711058", "vencimiento": dentro(32), "importe": 900},
        {"clase": "Pagare", "numero": "7711059", "vencimiento": dentro(62), "importe": round(aplazado["importe"] + 25 - 900, 2)}]})
    cheque = documentar("Cobro", [vendida(3, 20, 310)], hace(6), operativa, ("Cheque", "3300417", hace(6), None), entidad="Ibercaja", cruzado=True)[0]
    llamar("POST", "/tesoreria/efectos/liquidar", {"efectos": [cheque["id"]], "fecha": hace(5)})
    impagado = documentar("Cobro", [vendida(2, 48, 780)], hace(45), operativa, ("Pagare", "5500231", hace(9), None), entidad="Banco Santander")[0]
    llamar("POST", "/tesoreria/efectos/liquidar", {"efectos": [impagado["id"]], "gastos": {"comisiones": 4.5, "iva": 0}})
    llamar("POST", "/tesoreria/efectos/devolver", {"efectos": [{"id": impagado["id"], "motivo": "Falta de fondos", "gastos": 38.6}], "fecha": hace(6), "repercutir": True})
    emitidos = documentar("Pago", [por_pagar("distribuidora", "DG-0958", "Cartelería y rotulación", 12, 1950, "627")], hace(4), pagos,
                          ("Pagare", "4400017", dentro(26), 1180), ("Pagare", "4400018", dentro(56), 1179.5))
    llamar("POST", f"/tesoreria/efectos/{emitidos[0]['id']}/entregar", {"fecha": hace(3)})
    paso(f"6 recibidos: 4 en cartera ({', '.join(x['numero'] for x in renovados)} renuevan el {aplazado['numero']}), un cheque ingresado y un pagaré devuelto; y 2 pagarés emitidos")

    print("\n¡Listo! Datos de demo cargados.")
    credenciales()


def credenciales():
    print("\n" + "─" * 48)
    print(f"  Entra en:   {BASE}")
    print(f"  Usuario:    {EMAIL}")
    print(f"  Contraseña: {PASS}")
    for correo, nombre, rol, _ in EQUIPO.values():
        print(f"  {nombre} ({rol}): {correo}, con la misma contraseña")
    print("─" * 48)


if __name__ == "__main__":
    main()

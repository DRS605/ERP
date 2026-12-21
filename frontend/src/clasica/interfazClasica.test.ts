// Interfaz clásica (wwwroot/index.html): cada botón llama a SU función.
//
// En un script clásico, si dos funciones globales se llaman igual gana la última y la primera deja de
// existir sin ningún error. Así estaban rotos «PDF» del pedido y del albarán de venta (pedían
// /facturas//pedidos-venta/…), «+ Nueva solicitud» de compras (abría la de aprobación), la regla de
// contabilización (abría la de aprobación) y el cuadro del inmovilizado (pedía el de un préstamo).
import ts from "typescript";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, codigoInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

function scriptsInline(html: string): string[] {
  return [...html.matchAll(/<script(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/g)].map((m) => m[1]);
}

function declaracionesGlobales(fuente: ts.SourceFile): Map<string, number[]> {
  const nombres = new Map<string, number[]>();
  const anotar = (nombre: string, nodo: ts.Node) => {
    const linea = fuente.getLineAndCharacterOfPosition(nodo.getStart(fuente)).line + 1;
    nombres.set(nombre, [...(nombres.get(nombre) ?? []), linea]);
  };
  for (const st of fuente.statements) {
    if (ts.isFunctionDeclaration(st) && st.name) anotar(st.name.text, st);
    else if (ts.isClassDeclaration(st) && st.name) anotar(st.name.text, st);
    else if (ts.isVariableStatement(st))
      for (const d of st.declarationList.declarations) if (ts.isIdentifier(d.name)) anotar(d.name.text, d);
  }
  return nombres;
}

function asignacionesAWindow(fuente: ts.SourceFile): Set<string> {
  const nombres = new Set<string>();
  const visitar = (n: ts.Node) => {
    if (
      ts.isBinaryExpression(n) &&
      n.operatorToken.kind === ts.SyntaxKind.EqualsToken &&
      ts.isPropertyAccessExpression(n.left) &&
      n.left.expression.getText(fuente) === "window"
    )
      nombres.add(n.left.name.text);
    ts.forEachChild(n, visitar);
  };
  visitar(fuente);
  return nombres;
}

describe("Interfaz clásica: estructura del script", () => {
  const scripts = scriptsInline(codigoInterfazClasica);
  const fuente = ts.createSourceFile("clasica.js", scripts.join("\n;\n"), ts.ScriptTarget.Latest, true, ts.ScriptKind.JS);
  const globales = declaracionesGlobales(fuente);

  it("el script se analiza sin errores de sintaxis", () => {
    expect(scripts.length).toBeGreaterThan(0);
    const diagnosticos = (fuente as unknown as { parseDiagnostics: ts.Diagnostic[] }).parseDiagnostics;
    expect(diagnosticos.map((d) => ts.flattenDiagnosticMessageText(d.messageText, "\n"))).toEqual([]);
  });

  it("no hay dos funciones (ni variables) globales con el mismo nombre", () => {
    const repetidas = [...globales].filter(([, lineas]) => lineas.length > 1).map(([n, l]) => `${n} (líneas ${l.join(", ")})`);
    expect(repetidas).toEqual([]);
  });

  it("cada manejador on…=\"…\" llama a una función que existe", () => {
    const enWindow = asignacionesAWindow(fuente);
    const integradas = new Set(["if", "event", "this", "window", "document", "location", "history", "alert", "confirm", "setTimeout", "navigator", "print"]);
    const llamadas = new Set(
      [...codigoInterfazClasica.matchAll(/\bon(?:click|change|input|submit|keydown|keyup|blur|focus)\s*=\s*["']\s*(?:return\s+)?(?:await\s+)?([A-Za-z_$][\w$]*)\s*\(/g)].map(
        (m) => m[1],
      ),
    );
    expect(llamadas.size).toBeGreaterThan(100);
    const sinDefinir = [...llamadas].filter((n) => !globales.has(n) && !enWindow.has(n) && !integradas.has(n));
    expect(sinDefinir).toEqual([]);
  });
});

describe("Interfaz clásica: cada botón llama a su función", () => {
  let ui: InterfazClasica;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
  });

  afterEach(() => {
    // Ningún onclick puede fallar al compilarse o ejecutarse (p. ej. por un apóstrofo en los datos).
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("el PDF del pedido de venta pide la ruta del pedido y lo abre", async () => {
    ui.responder("/pedidos-venta/P1/pdf", { tipo: "application/pdf", cuerpo: "%PDF" });
    await ui.win.pedidoVentaPdf("P1");
    expect(ui.peticiones.map((p) => p.url)).toEqual(["/pedidos-venta/P1/pdf"]);
    expect(ui.pestanas).toHaveLength(1);
    expect(ui.textoToast()).toBe("");
  });

  it("el PDF del albarán de venta pide la ruta del albarán y lo abre", async () => {
    ui.responder("/albaranes-venta/A1/pdf", { tipo: "application/pdf", cuerpo: "%PDF" });
    await ui.win.albaranVentaPdf("A1");
    expect(ui.peticiones.map((p) => p.url)).toEqual(["/albaranes-venta/A1/pdf"]);
    expect(ui.pestanas).toHaveLength(1);
  });

  it("el PDF de la factura pide /facturas/{id}/pdf y, al imprimir, lanza el diálogo", async () => {
    ui.responder("/facturas/F1/pdf", { tipo: "application/pdf", cuerpo: "%PDF" });
    let imprimir = 0;
    let alCargar: (() => void) | undefined;
    ui.win.open = (() => ({
      focus: () => undefined,
      print: () => {
        imprimir++;
      },
      addEventListener: (_: string, f: () => void) => {
        alCargar = f;
      },
    })) as unknown as typeof window.open;
    await ui.win.abrirPdfFactura("F1", true);
    expect(ui.peticiones.map((p) => p.url)).toEqual(["/facturas/F1/pdf"]);
    alCargar?.();
    expect(imprimir).toBe(1);
  });

  it("si el servidor rechaza el PDF se avisa con su mensaje", async () => {
    ui.responder("/albaranes-venta/X/pdf", { estado: 404, cuerpo: { title: "Albarán no encontrado." } });
    await ui.win.albaranVentaPdf("X");
    expect(ui.pestanas).toEqual([]);
    expect(ui.textoToast()).toBe("Albarán no encontrado.");
  });

  it("Compras · «+ Nueva solicitud» abre la solicitud de compra", async () => {
    ui.responder("/compras/solicitudes", { cuerpo: [] });
    await ui.win.vSolicitudes();
    ui.boton("+ Nueva solicitud").click();
    expect(ui.modalAbierto()).toBe(true);
    expect(ui.tituloModal()).toBe("Nueva solicitud de compra");
    expect(ui.doc.getElementById("sol_prov")).not.toBeNull();
  });

  it("Aprobaciones · «+ Solicitud» y «+ Regla» abren los de aprobación", async () => {
    ui.responder("/aprobaciones/reglas", { cuerpo: [{ tipoDocumento: "Gasto", umbralImporte: 500, activa: true }] });
    ui.responder("/aprobaciones/solicitudes", { cuerpo: [] });
    await ui.win.vAprobaciones();
    ui.boton("+ Solicitud").click();
    expect(ui.tituloModal()).toBe("Nueva solicitud de aprobación");
    ui.boton("+ Regla").click();
    expect(ui.tituloModal()).toBe("Nueva regla");
    ui.boton("Editar", ui.doc.getElementById("view")!).click();
    expect(ui.tituloModal()).toBe("Editar regla");
    expect((ui.doc.getElementById("rg_umbral") as HTMLInputElement).value).toBe("500");
  });

  it("Contabilidad · «+ Nueva regla» y «Editar» abren la regla de contabilización (también con apóstrofos)", async () => {
    ui.responder("/contabilidad/config", { cuerpo: { modo: "Completo" } });
    ui.responder("/contabilidad/reglas", {
      cuerpo: [{ id: "R1", sentido: "Venta", familia: "D'Oro & Co", tipoTercero: null, cuentaCodigo: "7001" }],
    });
    ui.responder("/contabilidad/cuentas", { cuerpo: [{ codigo: "7001", nombre: "Ventas de aceite" }] });
    ui.responder(/^\/contabilidad\/(pyg|balance-situacion|cuentas-anuales|modelo-200|verificacion|presupuesto-vs-real|ratios|comparativa|flujos-efectivo|cambios-patrimonio)/, {
      estado: 404,
    });
    await ui.win.vContabilidad();
    await ui.esperar();
    ui.boton("+ Nueva regla").click();
    expect(ui.tituloModal()).toBe("Nueva regla de contabilización");
    expect(ui.doc.getElementById("rg_cuenta")).not.toBeNull();

    const fila = [...ui.doc.querySelectorAll("#view tr")].find((tr) => tr.textContent?.includes("7001"))!;
    ui.boton("Editar", fila).click();
    expect(ui.tituloModal()).toBe("Editar regla");
    expect((ui.doc.getElementById("rg_familia") as HTMLInputElement).value).toBe("D'Oro & Co");
    expect((ui.doc.getElementById("rg_cuenta") as HTMLSelectElement).value).toBe("7001");
  });

  it("Contabilidad · la regla ofrece los tipos de clientes en ventas y los de proveedores en compras", async () => {
    ui.responder("/contabilidad/config", { cuerpo: { modo: "Completo" } });
    ui.responder("/contabilidad/reglas", {
      cuerpo: [{ id: "R1", sentido: "Compra", familia: null, tipoTercero: "Antiguo", cuentaCodigo: "6280" }],
    });
    ui.responder("/contabilidad/cuentas", { cuerpo: [{ codigo: "6280", nombre: "Suministros" }] });
    ui.responder("/tipos-tercero", {
      cuerpo: [
        { id: "T1", codigo: "MAY", nombre: "Mayorista", ambito: "Cliente", activo: true },
        { id: "T2", codigo: null, nombre: "Suministros", ambito: "Proveedor", activo: true },
        { id: "T3", codigo: null, nombre: "Grupo", ambito: "Ambos", activo: true },
        { id: "T4", codigo: null, nombre: "Retirado", ambito: "Cliente", activo: false },
      ],
    });
    ui.responder(/^\/contabilidad\/(pyg|balance-situacion|cuentas-anuales|modelo-200|verificacion|presupuesto-vs-real|ratios|comparativa|flujos-efectivo|cambios-patrimonio)/, {
      estado: 404,
    });
    await ui.win.vContabilidad();
    await ui.esperar();
    const opciones = () => [...(ui.doc.getElementById("rg_tipo") as HTMLSelectElement).options].map((o) => o.value);

    ui.boton("+ Nueva regla").click();
    await ui.esperar();
    expect(opciones()).toEqual(["", "Mayorista", "Grupo"]);
    const sentido = ui.doc.getElementById("rg_sentido") as HTMLSelectElement;
    sentido.value = "Compra";
    sentido.dispatchEvent(new Event("change"));
    expect(opciones()).toEqual(["", "Suministros", "Grupo"]);

    // Una regla con un tipo que ya no está en el maestro lo conserva al editarla.
    const fila = [...ui.doc.querySelectorAll("#view tr")].find((tr) => tr.textContent?.includes("6280"))!;
    ui.boton("Editar", fila).click();
    await ui.esperar();
    expect(opciones()).toEqual(["", "Suministros", "Grupo", "Antiguo"]);
    expect((ui.doc.getElementById("rg_tipo") as HTMLSelectElement).value).toBe("Antiguo");
  });

  it("Inmovilizado · «Cuadro» pide el cuadro del inmovilizado, no el de un préstamo", async () => {
    ui.responder("/contabilidad/inmovilizado", {
      cuerpo: [
        {
          id: "I1",
          codigo: "INM-1",
          descripcion: "Tractor",
          metodoContable: "Lineal",
          vidaUtilContable: 10,
          metodoFiscal: "Lineal",
          vidaUtilFiscal: 10,
          valorAdquisicion: 30000,
          amortizacionAcumulada: 3000,
          valorNetoContable: 27000,
          estado: "Activo",
        },
      ],
    });
    ui.responder("/contabilidad/inmovilizado/I1/cuadro", {
      cuerpo: { codigo: "INM-1", descripcion: "Tractor", baseAmortizable: 30000, amortizacionAcumulada: 3000, filas: [] },
    });
    await ui.win.vInmovilizado();
    ui.boton("Cuadro").click();
    await ui.esperar();
    expect(ui.peticiones.map((p) => p.url)).toContain("/contabilidad/inmovilizado/I1/cuadro");
    expect(ui.peticiones.some((p) => p.url.startsWith("/financiacion/"))).toBe(false);
    expect(ui.tituloModal()).toBe("Cuadro de amortización · INM-1");
  });

  it("Financiación · «Cuadro» abre el del préstamo aunque su descripción lleve apóstrofo", async () => {
    ui.responder("/financiacion", {
      cuerpo: [
        {
          id: "L1",
          tipo: "Prestamo",
          descripcion: "Préstamo d'Oro",
          entidad: "Banco",
          capital: 10000,
          tipoInteresAnual: 4,
          cuotaPeriodica: 500,
          numeroCuotas: 24,
          cuotasPagadas: 2,
          pendienteActual: 9000,
          proximaCuota: "2027-01-01",
          estado: "Vigente",
        },
      ],
    });
    ui.responder("/financiacion/L1/cuadro", {
      cuerpo: [{ numero: 1, fecha: "2026-01-01", cuota: 500, interes: 33, amortizacion: 467, pendiente: 9533, pagada: true }],
    });
    await ui.win.vFinanciacion();
    ui.boton("Cuadro").click();
    await ui.esperar();
    expect(ui.peticiones.map((p) => p.url)).toContain("/financiacion/L1/cuadro");
    expect(ui.tituloModal()).toBe("Cuadro de amortización · Préstamo d'Oro");
  });

  it("Campos personalizados · «Borrar» funciona aunque la etiqueta lleve apóstrofo", async () => {
    ui.responder("/personalizacion/campos", {
      cuerpo: [{ id: "C1", entidad: "Cliente", clave: "socio", etiqueta: "Nº d'socio", tipo: "Texto", activo: true, obligatorio: false, orden: 1 }],
    });
    ui.doc.getElementById("view")!.innerHTML = await ui.win.panelPersonalizacionHtml();
    ui.boton("Borrar", ui.doc.getElementById("view")!).click();
    await ui.esperar();
    expect(ui.confirmaciones).toEqual(["¿Borrar el campo «Nº d'socio» y todos sus valores?"]);
    expect(ui.peticiones.some((p) => p.metodo === "DELETE" && p.url === "/personalizacion/campos/C1")).toBe(true);
  });
});

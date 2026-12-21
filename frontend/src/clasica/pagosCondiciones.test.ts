// T6c2b en la interfaz clásica: la remesa de pagos lista solo lo que se puede pagar (con la cuenta del proveedor y el
// motivo de lo que no), se paga desde el banco de cargo elegido, y el contable ve y cambia la cuenta de gasto con la
// que se contabilizará cada documento pendiente.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const BANCOS = [
  { id: "bp1", alias: "Santander", iban: "ES91 0049 1500 0512 3456 7892", banco: "Santander", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES80 0081 0216 7300 0123 4567", banco: "Sabadell", predeterminada: false, activa: true },
];
const gasto = (id: string, extra: Record<string, unknown> = {}) => ({
  gastoId: id, concepto: `Gasto ${id}`, numeroFacturaProveedor: null, proveedorId: `p-${id}`, proveedorNombre: `Proveedor ${id}`,
  fechaGasto: "2026-12-01", vence: "2027-01-10", plazosPendientes: 1, totalPlazos: 1, vencido: false, pendiente: 100,
  iban: "ES79 2100 0813 6101 2345 6789", titular: null, bancoPagoId: null, bancoPago: null,
  pagable: true, motivo: null, transferible: true, motivoTransferencia: null, bloqueado: false, ...extra,
});

describe("Interfaz clásica: pagos con la cuenta del proveedor y el banco de cargo", () => {
  let ui: InterfazClasica;
  const chk = (id: string) => ui.doc.querySelector(`input.pag_chk[value='${id}']`) as HTMLInputElement;
  const listados = () => ui.peticiones.filter((p) => p.metodo === "GET" && p.url.startsWith("/tesoreria/pagos/pendientes")).map((p) => p.url);

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/empresas/actual", { cuerpo: { iban: "ES9121000418450200051332", identificadorAcreedor: "ES12000B12345674" } });
    ui.responder("/tesoreria/cuentas-bancarias/opciones", { cuerpo: BANCOS });
    ui.responder("/tesoreria/pagos/pendientes", (p) => ({
      cuerpo: [
        gasto("g1", { numeroFacturaProveedor: "F-9", vencido: true, vence: "2026-12-10", plazosPendientes: 2, totalPlazos: 3, pendiente: 200 }),
        gasto("g2", { iban: null, transferible: false, motivoTransferencia: "Proveedor g2 no tiene una cuenta bancaria para pagarle." }),
        gasto("g3", p.url.includes("cuenta=bp2")
          ? { bancoPagoId: "bp1", bancoPago: "Santander", pagable: false, motivo: "se le paga desde Santander (ES91 …): va en una remesa de esa cuenta." }
          : { bancoPagoId: "bp1", bancoPago: "Santander" }),
        gasto("g4", { pagable: false, bloqueado: true, motivo: "Proveedor g4 tiene los pagos bloqueados: litigio." }),
      ],
    }));
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("la remesa de pagos lista lo pendiente desde el banco predeterminado, con la cuenta del proveedor y el motivo de lo que no se paga", async () => {
    ui.win.ir("remesas");
    await ui.esperar();

    expect(listados()).toEqual(["/tesoreria/pagos/pendientes?cuenta=bp1"]);
    expect(ui.peticiones.some((p) => p.url === "/gastos")).toBe(false);
    const banco = ui.doc.getElementById("pag_banco") as HTMLSelectElement;
    expect(banco.value).toBe("bp1");

    const g1 = chk("g1").closest("tr")!;
    expect(g1.textContent).toContain("Fra. F-9");
    expect(g1.textContent).toContain("2 de 3 plazos");
    expect(g1.textContent).toContain("ES79 2100 0813 6101 2345 6789");
    expect(g1.querySelector("strong[style*='--neg']")?.textContent).toBe("10/12/2026");
    // Sin cuenta: se puede pagar por confirming, no por transferencia (el backend lo deja fuera con el motivo).
    expect(chk("g2").disabled).toBe(false);
    expect(chk("g2").closest("tr")!.querySelector("span[title^='Proveedor g2 no tiene']")?.textContent).toBe("Solo confirming");
    // Se le paga desde Santander, que es el banco de cargo: se puede.
    expect(chk("g3").disabled).toBe(false);
    expect(chk("g3").closest("tr")!.querySelector("span[title^='Banco propio']")?.textContent).toBe("Santander");
    // Pagos bloqueados: no se puede marcar.
    expect(chk("g4").disabled).toBe(true);
    expect(chk("g4").closest("tr")!.querySelector("span[title*='bloqueados']")?.textContent).toBe("Pagos bloqueados");

    banco.value = "bp2";
    banco.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(listados().pop()).toBe("/tesoreria/pagos/pendientes?cuenta=bp2");
    expect(chk("g3").disabled).toBe(true);
    expect(chk("g3").closest("tr")!.querySelector("span[title^='se le paga desde Santander']")?.textContent).toBe("Otro banco de cargo");

    const hasta = ui.doc.getElementById("pag_hasta") as HTMLInputElement;
    hasta.value = "2027-01-31";
    hasta.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(listados().pop()).toBe("/tesoreria/pagos/pendientes?cuenta=bp2&hasta=2027-01-31");
    expect((ui.doc.getElementById("pag_banco") as HTMLSelectElement).value).toBe("bp2");
  });

  it("las transferencias y el confirming salen del banco de cargo elegido, con la fecha de pago", async () => {
    ui.responder("/tesoreria/transferencias", { cuerpo: { fichero: "<Document/>", nombreArchivo: "transferencias.xml", numeroPagos: 1, total: 200, omitidos: [], ibanCargo: "ES80 0081 0216 7300 0123 4567" } });
    ui.responder("/tesoreria/confirming", { cuerpo: { fichero: "C68", nombreArchivo: "confirming.txt", numeroRegistros: 1, total: 100, omitidos: [], ibanCargo: "ES80 0081 0216 7300 0123 4567" } });
    ui.win.ir("remesas");
    await ui.esperar();
    const banco = ui.doc.getElementById("pag_banco") as HTMLSelectElement;
    banco.value = "bp2";
    banco.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    const fecha = ui.doc.getElementById("pag_fecha") as HTMLInputElement;
    fecha.value = "2027-01-05";
    fecha.dispatchEvent(new ui.win.Event("change"));

    chk("g1").checked = true;
    ui.boton("Generar transferencias SEPA").click();
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/tesoreria/transferencias")?.cuerpo)
      .toEqual({ gastoIds: ["g1"], fechaPago: "2027-01-05", cuentaBancariaId: "bp2" });
    expect(ui.textoToast()).toContain("con cargo en ES80 0081 0216 7300 0123 4567");

    chk("g2").checked = true;
    chk("g1").checked = false;
    ui.boton("Confirming (C68)").click();
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/tesoreria/confirming")?.cuerpo)
      .toEqual({ gastoIds: ["g2"], fechaPago: "2027-01-05", cuentaBancariaId: "bp2" });
  });

  it("desde la lista de pagos se paga con el banco predeterminado y se dice qué quedó fuera", async () => {
    ui.responder("/tesoreria/transferencias", { cuerpo: { fichero: "<Document/>", nombreArchivo: "t.xml", numeroPagos: 1, total: 50, omitidos: ["Gasto x: tiene los pagos bloqueados."], ibanCargo: "ES91 0049 1500 0512 3456 7892" } });
    ui.ejecutar('gridSeleccion=()=>[{id:"g1",pendiente:50,bloqueado:false,liquidado:false},{id:"g9",pendiente:0,bloqueado:false,liquidado:true}];');
    await ui.win.pagosTransferenciaSel("pagos");
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/tesoreria/transferencias")?.cuerpo)
      .toEqual({ gastoIds: ["g1"], cuentaBancariaId: "bp1" });
    expect(ui.textoToast()).toContain("con cargo en ES91 0049 1500 0512 3456 7892; 1 fuera");
  });
});

describe("Interfaz clásica: cuenta de gasto de los pendientes de contabilizar", () => {
  let ui: InterfazClasica;
  const PENDIENTES = [
    { id: "d1", sentido: "Compra", origenTipo: "Gasto", referencia: "Seguro nave", terceroNombre: "Mapfre", fechaDocumento: "2026-12-01", fechaRegistro: "2026-12-01", total: 300, cuentaResultado: "62500001" },
    { id: "d2", sentido: "Venta", origenTipo: "Factura", referencia: "FA2026/0007", terceroNombre: "Frutas Levante", fechaDocumento: "2026-12-02", fechaRegistro: "2026-12-02", total: 121, cuentaResultado: null },
  ];
  const campo = (ref: string) => ui.doc.querySelector(`input[aria-label$='de ${ref}']`) as HTMLInputElement;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/contabilidad/config", { cuerpo: { modo: "Completo", contabilizacionAutomatica: false } });
    ui.responder("/contabilidad/pendientes", { cuerpo: PENDIENTES });
    ui.responder("/contabilidad/cuentas", { cuerpo: [{ codigo: "700", nombre: "Ventas de mercaderías", grupo: 7 }, { codigo: "600", nombre: "Compras de mercaderías", grupo: 6 }] });
    ui.responder("/contabilidad/cuentas-gasto", { cuerpo: [{ codigo: "600", nombre: "Compras de mercaderías", enPlan: true }, { codigo: "625", nombre: "Primas de seguros", enPlan: false }] });
    for (const r of ["pyg", "balance-situacion", "cuentas-anuales", "modelo-200", "verificacion", "presupuesto-vs-real", "ratios", "comparativa", "flujos-efectivo", "cambios-patrimonio"]) {
      ui.responder(`/contabilidad/${r}`, { cuerpo: null });
    }
    ui.responder("/contabilidad/bloqueo", { cuerpo: { fechaBloqueo: null } });
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("muestra la cuenta fijada, propone las de gasto del plan y del PGC, y la cambia", async () => {
    ui.responder(/\/contabilidad\/pendientes\/d1\/cuenta$/, (p) => ({ cuerpo: { ...PENDIENTES[0], cuentaResultado: (p.cuerpo as { cuenta: string | null }).cuenta } }));
    ui.win.ir("contabilidad");
    await ui.esperar();

    const seguro = campo("Seguro nave");
    expect(seguro.value).toBe("62500001");
    expect(seguro.getAttribute("aria-label")).toBe("Cuenta de gasto de Seguro nave");
    expect(seguro.getAttribute("list")).toBe("pend_ctas_gasto");
    const gasto = [...ui.doc.querySelectorAll("#pend_ctas_gasto option")].map((o) => `${(o as HTMLOptionElement).value} ${o.textContent}`);
    expect(gasto).toEqual(["600 Compras de mercaderías", "625 Primas de seguros · se da de alta al contabilizar"]);
    // La factura de venta propone las cuentas de ingreso del plan; vacía, cada línea va a la de su artículo.
    const factura = campo("FA2026/0007");
    expect(factura.value).toBe("");
    expect([...ui.doc.querySelectorAll("#pend_ctas_ingreso option")].map((o) => (o as HTMLOptionElement).value)).toEqual(["700"]);

    seguro.value = " 62900002 ";
    seguro.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ui.peticiones.find((p) => p.metodo === "PUT" && p.url === "/contabilidad/pendientes/d1/cuenta")?.cuerpo).toEqual({ cuenta: "62900002" });
    expect(seguro.value).toBe("62900002");
    expect(ui.textoToast()).toBe("Se contabilizará en la cuenta 62900002.");

    seguro.value = "";
    seguro.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ui.peticiones.filter((p) => p.metodo === "PUT" && p.url === "/contabilidad/pendientes/d1/cuenta").pop()?.cuerpo).toEqual({ cuenta: null });
    expect(ui.textoToast()).toBe("Cada línea se contabilizará en la cuenta de su artículo.");
  });

  it("enseña el asiento que saldría, con el porqué de cada cuenta", async () => {
    ui.responder("/contabilidad/pendientes/d2/propuesta", { cuerpo: {
      documentoId: "d2", referencia: "FA2026/0007", fechaRegistro: "2026-12-02", concepto: "Factura FA2026/0007", totalDebe: 121, totalHaber: 121, impedimento: "El periodo está cerrado.",
      apuntes: [
        { cuentaCodigo: "43000001", cuentaNombre: "Frutas Levante", concepto: null, debe: 121, haber: 0, motivo: null, cuentaNueva: false },
        { cuentaCodigo: "70010", cuentaNombre: "Ventas de miel", concepto: null, debe: 0, haber: 100, motivo: "Familia «Miel»", cuentaNueva: true },
      ],
    } });
    ui.win.ir("contabilidad");
    await ui.esperar();
    (ui.doc.querySelector("button[aria-label='Ver el asiento de FA2026/0007']") as HTMLButtonElement).click();
    await ui.esperar();
    const cuerpo = ui.doc.getElementById("modalBody") as HTMLElement;
    expect(ui.doc.getElementById("modalTitle")?.textContent).toBe("Asiento de FA2026/0007");
    expect(cuerpo.textContent).toContain("No se puede contabilizar: El periodo está cerrado.");
    expect([...cuerpo.querySelectorAll("tbody tr")].map((f) => [...f.children].map((c) => c.textContent).slice(0, 3))[1]).toEqual(["70010", "Ventas de miel, se da de alta", "Familia «Miel»"]);
    expect((ui.doc.getElementById("modalOk") as HTMLElement).style.display).toBe("none");
  });

  it("no envía una cuenta mal escrita y, si el servidor la rechaza, vuelve a la que tenía", async () => {
    ui.responder(/\/contabilidad\/pendientes\/d1\/cuenta$/, {
      estado: 400, tipo: "application/problem+json",
      cuerpo: { title: "La cuenta 5550001 no existe en el plan contable ni cuelga de ninguna de sus cuentas.", status: 400 },
    });
    ui.win.ir("contabilidad");
    await ui.esperar();
    const seguro = campo("Seguro nave");

    seguro.value = "62a";
    seguro.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ui.peticiones.some((p) => p.metodo === "PUT")).toBe(false);
    expect(ui.textoToast()).toBe("La cuenta son de 3 a 12 dígitos (vacía: la de sus artículos).");

    seguro.value = "5550001";
    seguro.dispatchEvent(new ui.win.Event("change"));
    await ui.esperar();
    expect(ui.textoToast()).toContain("no existe en el plan contable");
    expect(seguro.value).toBe("62500001");
  });
});

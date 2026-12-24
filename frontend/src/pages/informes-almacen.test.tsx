import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, permisos, descargarListado } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), permisos: { sin: "" }, descargarListado: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado }));

import { KardexArticulo } from "../components/KardexArticulo";
import type { Kardex, Movido, RenglonMovimientos, RenglonRotacion, RenglonValoracion } from "../lib/informesAlmacen";
import { existenciasDePrueba, renglonDePrueba } from "../lib/reservas.fixture";
import { EntradasSalidasPeriodo, RotacionExistencias, ValoracionExistencias } from "./InformesAlmacen";
import { Produccion } from "./Produccion";
import { Stock } from "./Stock";

const ALMACENES = [{ id: "a1", codigo: "GEN", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "TDA", nombre: "Tienda", activo: true }];
const NADA: Movido = { cantidad: 0, importe: 0 };
const valorado = (cambio: Partial<RenglonValoracion> = {}): RenglonValoracion => ({
  productoId: "p1", codigo: "CAJ", nombre: "Caja", familia: "Envases", unidad: "ud", almacen: null, ubicacion: null, lote: null, loteId: null, caducidad: null, cantidad: 130, coste: 3, valor: 390, costeLote: null, porcentaje: 100, articulos: 1, ...cambio,
});
const movido = (cambio: Partial<RenglonMovimientos> = {}): RenglonMovimientos => ({
  productoId: "p1", codigo: "CAJ", nombre: "Caja", familia: "Envases", unidad: "ud", articulos: 1, inicial: { cantidad: 100, importe: 200 }, compras: { cantidad: 70, importe: 280 }, fabricado: NADA, otrasEntradas: NADA, ventas: NADA, componentes: NADA,
  consumos: { cantidad: -10, importe: -30 }, bajas: { cantidad: -30, importe: -60 }, regularizaciones: NADA, traspasos: NADA, cambioDeValor: 0, final: { cantidad: 130, importe: 390 }, ...cambio,
});
const rotado = (cambio: Partial<RenglonRotacion> = {}): RenglonRotacion => ({
  productoId: "p1", codigo: "CAJ", articulo: "Caja", familia: "Envases", unidad: "ud", hay: 60, valor: 60, medio: 80, valorMedio: 80, salidas: 40, costeSalidas: 40, dias: 20, rotacion: 9.13, cobertura: 30, ultimaEntrada: "2026-01-01", ultimaSalida: "2026-01-11", diasParado: 9, ...cambio,
});

let respuestas: Record<string, unknown>;
const Donde = () => <span data-testid="donde">{useLocation().pathname + useLocation().search}</span>;
const montar = (ruta: string, elemento: React.JSX.Element) => render(
  <ProveedorToast><MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path={ruta.split("?")[0]} element={elemento} /><Route path="*" element={<p>Otra pantalla</p>} /></Routes></MemoryRouter></ProveedorToast>);
const pedidas = (con: string) => get.mock.calls.map(([r]) => r as string).filter((r) => r.startsWith(con));
const ultima = (con: string) => pedidas(con).slice(-1)[0];

beforeEach(() => {
  permisos.sin = "";
  get.mockReset();
  post.mockReset();
  descargarListado.mockReset().mockResolvedValue(undefined);
  respuestas = { "/inventario/almacenes": ALMACENES, "/familias": [{ id: "f1", nombre: "Envases" }] };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]] ?? []));
});

describe("Valoración de existencias", () => {
  const VALORACION = { fecha: "2026-12-23", metodo: "Pmp", detalle: "Articulo", filtros: [], filas: [valorado(), valorado({ productoId: "p2", codigo: "REG", nombre: "Regalo", cantidad: 5, coste: 0, valor: 0, porcentaje: 0 })], valor: 390, articulos: 2, negativos: 1, sinCoste: 1 };
  beforeEach(() => { respuestas["/inventario/informes/valoracion"] = VALORACION; });

  it("dice lo que valen, lo que no tiene coste y lo que está en negativo, y lleva al kardex", async () => {
    montar("/valoracion-existencias", <ValoracionExistencias />);
    const cifras = await screen.findByLabelText("Cifras de la valoración");
    expect(cifras).toHaveTextContent(/Valor390,00 €Por precio medio ponderado, a 23\/12\/2026/);
    expect(cifras).toHaveTextContent("Sin coste1Cuentan como si no valieran nada");
    expect(screen.getByText("130 ud")).toBeInTheDocument();
    expect(screen.getByText("Sin coste", { selector: ".pill" })).toBeInTheDocument();
    fireEvent.click(screen.getByText("Caja"));
    expect(screen.getByTestId("donde")).toHaveTextContent("/productos/p1?pestana=kardex");
  });

  it("se reparte por almacén, se filtra y se pide la de otro día, que queda en la dirección y va a los impresos", async () => {
    montar("/valoracion-existencias", <ValoracionExistencias />);
    await screen.findByText("Caja");
    respuestas["/inventario/informes/valoracion"] = { ...VALORACION, detalle: "Almacen", negativos: 0, filas: [valorado({ productoId: null, codigo: null, nombre: "Central", cantidad: null, coste: null, valor: 300, porcentaje: 76.92 })] };
    fireEvent.click(screen.getByText("Por almacén"));
    expect(await screen.findByText("76,92 %")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Al acabar el día"), { target: { value: "2026-06-30" } });
    fireEvent.change(await screen.findByLabelText("Familia"), { target: { value: "f1" } });
    await waitFor(() => expect(ultima("/inventario/informes/valoracion")).toBe("/inventario/informes/valoracion?familiaId=f1&fecha=2026-06-30&detalle=Almacen"));
    expect(screen.getByTestId("donde")).toHaveTextContent("/valoracion-existencias?familiaId=f1&fecha=2026-06-30&detalle=Almacen");
    fireEvent.click(screen.getByText("PDF"));
    expect(descargarListado).toHaveBeenCalledWith("/inventario/informes/valoracion/lista.pdf?familiaId=f1&fecha=2026-06-30&detalle=Almacen", "valoracion-existencias.pdf");
  });

  it("lleva a lo que está en negativo, y sin permiso no ofrece la hoja de cálculo", async () => {
    permisos.sin = "datos.exportar";
    montar("/valoracion-existencias", <ValoracionExistencias />);
    fireEvent.click(await screen.findByText("Ver lo que está en negativo"));
    expect(screen.getByTestId("donde")).toHaveTextContent("/stock?vista=Sitio&cuales=Negativas");
    expect(screen.queryByText("Hoja de cálculo")).toBeNull();
  });
});

describe("Entradas y salidas por periodo", () => {
  const INFORME = { desde: "2026-02-01", hasta: "2026-12-23", metodo: "Pmp", filtros: [], filas: [movido()], total: movido() };
  beforeEach(() => { respuestas["/inventario/informes/movimientos"] = INFORME; });

  it("solo enseña las columnas de lo que se ha movido, en cantidad o en euros", async () => {
    montar("/entradas-salidas?desde=2026-02-01&hasta=2026-12-23", <EntradasSalidasPeriodo />);
    const cifras = await screen.findByLabelText("Cifras del periodo");
    expect(cifras).toHaveTextContent("Valía200,00 €Antes del 01/02/2026Ha entrado280,00 €Ha salido−90,00 €Vale390,00 €Al acabar el 23/12/2026");
    const tabla = screen.getByRole("table");
    expect(within(tabla).getByText("Compras")).toBeInTheDocument();
    expect(within(tabla).getByText("Bajas")).toBeInTheDocument();
    expect(within(tabla).queryByText("Traspasos")).toBeNull();
    expect(within(tabla).getByText("−30")).toHaveClass("neg");
    fireEvent.click(screen.getByText("Euros"));
    expect((await within(screen.getByRole("table")).findAllByText("−60,00 €")).length).toBeGreaterThan(0);
    fireEvent.click(screen.getByText("PDF"));
    expect(descargarListado).toHaveBeenCalledWith("/inventario/informes/movimientos/lista.pdf?desde=2026-02-01&hasta=2026-12-23&enEuros=true", "entradas-y-salidas.pdf");
    fireEvent.click(screen.getByText("Caja"));
    expect(screen.getByTestId("donde")).toHaveTextContent("/productos/p1?pestana=kardex&desde=2026-02-01&hasta=2026-12-23");
  });

  it("por familias solo se mide en euros, y dice cuánto ha cambiado el valor de lo que ya había", async () => {
    const familia = movido({ productoId: null, codigo: null, unidad: null, nombre: "Envases", cambioDeValor: 25 });
    respuestas["/inventario/informes/movimientos"] = { ...INFORME, filas: [familia], total: familia };
    montar("/entradas-salidas?porFamilia=true", <EntradasSalidasPeriodo />);
    expect(await screen.findByText("Cambio de valor")).toBeInTheDocument();
    expect(screen.getByLabelText("Cifras del periodo")).toHaveTextContent("Cambio de valor: 25,00 €");
    expect(screen.queryByText("Euros")).toBeNull();
    expect(pedidas("/inventario/informes/movimientos")[0]).toContain("porFamilia=true");
  });
});

describe("Rotación de existencias", () => {
  it("cuenta las veces al año, para cuánto queda y lo que lleva parado, y filtra lo parado", async () => {
    respuestas["/inventario/informes/rotacion"] = {
      desde: "2026-01-01", hasta: "2026-01-20", metodo: "Pmp", filtros: [], valor: 100, valorMedio: 120, costeSalidas: 40, rotacion: 6.08, sinSalidas: 40,
      filas: [rotado(), rotado({ productoId: "p2", codigo: "PAR", articulo: "Parado", salidas: 0, rotacion: 0, cobertura: null, ultimaSalida: null, diasParado: 200 }),
        rotado({ productoId: "p3", codigo: "NUE", articulo: "Nuevo", dias: 1, rotacion: null, cobertura: null, diasParado: 0 })],
    };
    montar("/rotacion-existencias", <RotacionExistencias />);
    expect(await screen.findByLabelText("Cifras de la rotación")).toHaveTextContent("Rotación6,08 veces al añoDel 01/01/2026 al 20/01/2026Ha salido40,00 €");
    expect(screen.getByText("30 días")).toBeInTheDocument();
    expect(screen.getByText("200 días")).toHaveClass("pill", "err");
    fireEvent.change(screen.getByLabelText("Parados"), { target: { value: "180" } });
    await waitFor(() => expect(ultima("/inventario/informes/rotacion")).toContain("paradosDias=180"));
  });
});

describe("Kardex del artículo", () => {
  const KARDEX: Kardex = {
    desde: null, hasta: null, metodo: "Pmp", saldoInicial: 0, valorInicial: 0, entradas: { cantidad: 170, importe: 480 }, salidas: { cantidad: -10, importe: -30 }, cambioDeValor: 0, saldoFinal: 160, valorFinal: 450,
    lineas: [
      { id: "m1", fecha: "2026-01-10", clase: "Compra", almacenId: "a1", almacen: "Central", ubicacion: null, lote: null, motivo: "Recepción de compra", referencia: "AC-1", usuario: "Ana", origenTipo: "AlbaranCompra", origenId: "x", cantidad: 170, coste: 2.8235, importe: 480, saldo: 170, valor: 480 },
      { id: "m2", fecha: "2026-02-10", clase: "Baja", almacenId: "a1", almacen: "Central", ubicacion: "A-01", lote: null, motivo: "Rotura", referencia: "SAL2026-1", usuario: "Ana", origenTipo: "DocumentoAlmacen", origenId: "d1", cantidad: -10, coste: 3, importe: -30, saldo: 160, valor: 450 },
    ],
  };
  const ARTICULO = { id: "p1", referencia: "CAJ", unidad: "ud", seguimiento: "Ninguno" as const };

  it("enseña cada movimiento con su coste y lo que va quedando, y lleva a su documento", async () => {
    respuestas["/inventario/kardex/p1"] = KARDEX;
    montar("/productos/p1", <KardexArticulo articulo={ARTICULO} />);
    expect(await screen.findByLabelText("Resumen del kardex")).toHaveTextContent("Había0 ud0,00 €Ha entrado170 ud480,00 €Ha salido−10 ud−30,00 €Queda160 ud450,00 €, por precio medio ponderado");
    expect(screen.getByText("+170")).toBeInTheDocument();
    expect(screen.queryByText("Lote")).toBeNull();
    fireEvent.click(screen.getByText("SAL2026-1"));
    expect(screen.getByTestId("donde")).toHaveTextContent("/documentos-almacen/d1");
  });

  it("se mira por fechas, por almacén y por lote", async () => {
    respuestas["/inventario/kardex/p1"] = KARDEX;
    montar("/productos/p1?pestana=kardex&desde=2026-02-01", <KardexArticulo articulo={{ ...ARTICULO, seguimiento: "Lote" }} />);
    await screen.findByText("Rotura");
    expect(pedidas("/inventario/kardex")[0]).toBe("/inventario/kardex/p1?desde=2026-02-01");
    fireEvent.change(screen.getByLabelText("Almacén del kardex"), { target: { value: "a2" } });
    fireEvent.change(screen.getByLabelText("Lote"), { target: { value: "L-1" } });
    await waitFor(() => expect(ultima("/inventario/kardex")).toBe("/inventario/kardex/p1?desde=2026-02-01&almacenId=a2&lote=L-1"));
    fireEvent.click(screen.getByText("Hoja de cálculo"));
    expect(descargarListado).toHaveBeenCalledWith("/inventario/kardex/p1/lista.csv?desde=2026-02-01&almacenId=a2&lote=L-1", "kardex-CAJ.csv");
  });
});

describe("Dejar a cero lo que está en negativo", () => {
  beforeEach(() => { respuestas["/inventario/existencias"] = existenciasDePrueba([renglonDePrueba({ articulo: "Caja", fisico: -3 })]); });

  it("prepara la regularización del almacén elegido y la abre", async () => {
    post.mockResolvedValue([{ documentoId: "d9", almacenId: "a2", almacen: "Tienda", negativos: 1, lineas: 2 }]);
    montar("/stock?cuales=Negativas&almacenId=a2", <Stock />);
    fireEvent.click(await screen.findByText("Dejar a cero"));
    expect(await screen.findByText(/Se prepara una regularización de «Tienda», en borrador/)).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText(/Descontarlo antes de lo que hay/));
    fireEvent.click(screen.getByText("Preparar regularización"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/existencias/negativas/preparar", { almacenId: "a2", compensar: false }));
    await waitFor(() => expect(screen.getByTestId("donde")).toHaveTextContent("/documentos-almacen/d9"));
  });

  it("si hay varios almacenes, enseña la de cada uno", async () => {
    post.mockResolvedValue([{ documentoId: "d1", almacenId: "a1", almacen: "Central", negativos: 1, lineas: 1 }, { documentoId: "d2", almacenId: "a2", almacen: "Tienda", negativos: 4, lineas: 6 }]);
    montar("/stock?cuales=Negativas", <Stock />);
    fireEvent.click(await screen.findByText("Dejar a cero"));
    fireEvent.click(await screen.findByText("Preparar regularización"));
    const dialogo = await screen.findByRole("dialog", { name: "Regularizaciones preparadas" });
    expect(dialogo).toHaveTextContent("Tienda: 4 líneas en negativo");
  });

  it("solo se ofrece al mirar lo que está en negativo", async () => {
    montar("/stock", <Stock />);
    await screen.findByText("Caja");
    expect(screen.queryByText("Dejar a cero")).toBeNull();
  });
});

describe("Coste de lo fabricado", () => {
  const ORDEN = { id: "o1", ejercicio: 2026, numero: 1, numeroCompleto: "OF2026-1", productoId: "p1", productoNombre: "Mesa", cantidad: 10, almacenId: "a1", fecha: "2026-12-01", estado: "EnCurso", creadoEn: "", terminadaEn: null, componentes: [] };

  it("al terminar se dicen los otros costes y la orden cuenta a cuánto ha salido cada unidad", async () => {
    respuestas["/produccion/ordenes"] = [ORDEN];
    respuestas["/produccion/ordenes/o1/disponibilidad"] = { ordenId: "o1", completa: true, componentes: [], trazabilidad: "Ninguna" };
    post.mockResolvedValue({ ...ORDEN, estado: "Terminada" });
    montar("/produccion", <Produccion />);
    fireEvent.click(await screen.findByText("Mesa"));
    fireEvent.click(await screen.findByText("Terminar"));
    fireEvent.change(await screen.findByLabelText("Otros costes (€)"), { target: { value: "-5" } });
    fireEvent.click(screen.getByText("Terminar orden"));
    expect(await screen.findByText("Los otros costes son un importe, de cero en adelante.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Otros costes (€)"), { target: { value: "25,5" } });
    respuestas["/produccion/ordenes"] = [{ ...ORDEN, estado: "Terminada", costeComponentes: 160, otrosCostes: 25.5, costeUnitario: 18.55 }];
    fireEvent.click(screen.getByText("Terminar orden"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/produccion/ordenes/o1/terminar", expect.objectContaining({ otrosCostes: 25.5 })));
    fireEvent.click(await screen.findByText("18,55 €"));
    expect(await screen.findByText(/Ha costado 160,00 € de componentes y 25,50 € de otros costes: 18,55 € cada unidad/)).toBeInTheDocument();
  });
});

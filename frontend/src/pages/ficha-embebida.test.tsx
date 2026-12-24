import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen, fireEvent, waitFor } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";

// T5c: /ficha/{cliente|proveedor}/{id|nuevo} es la ficha sola que abre la interfaz clásica en un marco.
// Dentro del marco avisa a la clásica (cerrada, guardada, cambio, sin-sesion); fuera, vuelve a la lista.
const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));
const marco = vi.hoisted(() => ({ dentro: true, avisar: vi.fn() }));
vi.mock("../lib/marco", () => ({ dentroDeMarco: () => marco.dentro, avisarMarco: marco.avisar }));
const auth = vi.hoisted(() => ({ autenticado: true }));
vi.mock("../lib/auth", () => ({ useAuth: () => ({ autenticado: auth.autenticado }) }));

import { FichaEmbebida } from "./FichaEmbebida";
import { ProveedorToast } from "../lib/toast";
import { ARTICULO } from "../lib/articulos.fixture";

const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", nifIva: null, email: "compras@levante.es",
  calle: "", codigoPostal: "", poblacion: "Valencia", provincia: "", pais: "ES", porcentajeIrpfDefecto: 0, activo: true, recargoEquivalencia: false,
  iban: null, tipo: null, formaPagoDefectoId: null, limiteRiesgo: null, esAdministracionPublica: false, dir3OficinaContable: null, dir3OrganoGestor: null,
  dir3UnidadTramitadora: null, actividadNegocioId: null, comercialId: null, tarifaId: null, zonaRepartoId: null, transportistaHabitualId: null,
  sujetoId: "s1", esPotencial: false, descuentoProntoPago: 0, portes: "NoAplica", incoterm: null, observaciones: null, observacionesDocumentos: null,
  regimenIva: "General", excluirModelo347: false,
};

function respuesta(ruta: string) {
  const camino = ruta.split("?")[0];
  if (camino === "/clientes/c1") return Promise.resolve(CLIENTE);
  if (camino === "/clientes/c404") return Promise.reject(new Error("No existe el cliente."));
  if (camino === "/contabilidad/subcuenta-siguiente") return Promise.resolve({ tipo: "Cliente", terceroId: "", cuentaCodigo: "430", individual: false });
  if (camino === "/contabilidad/subcuenta") return Promise.resolve({ tipo: "Cliente", terceroId: "c1", cuentaCodigo: "430", individual: false });
  if (camino.endsWith("/siguiente-codigo")) return Promise.resolve({ codigo: "14" });
  if (camino === "/sujetos/identificar") return Promise.resolve(null);
  return Promise.resolve([]);
}

function abrir(ruta: string) {
  render(
    <ProveedorToast>
      <MemoryRouter initialEntries={[ruta]}>
        <Routes>
          <Route path="/ficha/:entidad/:id" element={<FichaEmbebida />} />
          <Route path="/clientes" element={<p>Lista de clientes</p>} />
          <Route path="/acreedores" element={<p>Lista de acreedores</p>} />
          <Route path="/login" element={<p>Pantalla de entrada</p>} />
        </Routes>
      </MemoryRouter>
    </ProveedorToast>,
  );
}

beforeEach(() => {
  marco.dentro = true;
  marco.avisar.mockReset();
  auth.autenticado = true;
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation(respuesta);
  put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => Promise.resolve(ruta === "/clientes/c1" ? { ...CLIENTE, ...cuerpo } : null));
  post.mockResolvedValue({});
});

afterEach(() => document.documentElement.classList.remove("embebida"));

describe("Ficha embebida en la interfaz clásica", () => {
  it("abre el cliente, deja el fondo transparente y avisa al cerrar", async () => {
    abrir("/ficha/cliente/c1");
    expect(await screen.findByRole("dialog", { name: /Mercados Levante SA/ })).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/clientes/c1");
    expect(document.documentElement.classList.contains("embebida")).toBe(true);

    fireEvent.click(screen.getByText("Cancelar"));
    expect(marco.avisar).toHaveBeenCalledWith("cerrada", { mensaje: undefined, id: undefined });
  });

  it("al guardar avisa a la clásica con el mensaje y el id", async () => {
    abrir("/ficha/cliente/c1");
    await screen.findByRole("dialog", { name: /Mercados Levante SA/ });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(marco.avisar).toHaveBeenCalledWith("guardada", { mensaje: "Cliente guardado.", id: "c1" }));
    expect(put).toHaveBeenCalledWith("/clientes/c1", expect.objectContaining({ nombre: "Mercados Levante SA" }));
  });

  it("el alta de proveedor con ?acreedor=1 nace como acreedor y no pide ningún tercero", async () => {
    abrir("/ficha/proveedor/nuevo?acreedor=1");
    expect(await screen.findByRole("dialog")).toBeInTheDocument();
    expect((screen.getByLabelText("Acreedor (servicios y gastos)") as HTMLInputElement).checked).toBe(true);
    expect(get.mock.calls.map(([r]) => r)).not.toContain("/proveedores/nuevo");
  });

  it("con ?pestana=empresa se abre en las condiciones en la empresa; una pestaña que no existe abre Datos", async () => {
    abrir("/ficha/cliente/c1?pestana=empresa");
    await screen.findByRole("dialog", { name: /Mercados Levante SA/ });
    expect(screen.getByRole("tab", { name: /^Empresa/ })).toHaveAttribute("aria-selected", "true");
    cleanup();

    abrir("/ficha/cliente/c1?pestana=inventada");
    await screen.findByRole("dialog", { name: /Mercados Levante SA/ });
    expect(screen.getByRole("tab", { name: /^Datos/ })).toHaveAttribute("aria-selected", "true");
  });

  it("abre el transportista en la pestaña pedida y el alta propone su código", async () => {
    get.mockImplementation((ruta: string) =>
      ruta === "/transportistas/t1"
        ? Promise.resolve({
            id: "t1", codigo: "TBA", nombre: "Transportes Bajo Aragón SL", nifFiscal: null, sujetoId: "s1", tipo: "Carretera", telefono: null, email: null,
            calle: null, codigoPostal: null, poblacion: null, provincia: null, pais: "ES", autorizacion: null, proveedorId: null, proveedor: null,
            observaciones: null, activo: true, fechaBaja: null, creadoEn: null, actualizadoEn: null,
            vehiculos: [{ id: "v1", matricula: "1234BCD", tipo: "Tractora", marcaModelo: null, taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, activo: true }],
            conductores: [], rutas: 0, clientes: 0, proveedores: 0,
          })
        : respuesta(ruta),
    );
    abrir("/ficha/transportista/t1?pestana=vehiculos");
    expect(await screen.findByRole("dialog", { name: /Transportes Bajo Aragón SL/ })).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: /^Vehículos/ })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Matrícula del vehículo 1")).toHaveValue("1234BCD");
    cleanup();

    abrir("/ficha/transportista/nuevo");
    expect(await screen.findByText("Código 14")).toBeInTheDocument();
  });

  it("si no se puede abrir lo dice y el botón cierra el marco", async () => {
    abrir("/ficha/cliente/c404");
    expect(await screen.findByRole("alert")).toHaveTextContent("No existe el cliente.");
    fireEvent.click(screen.getByText("Cerrar"));
    expect(marco.avisar).toHaveBeenCalledWith("cerrada", { mensaje: undefined, id: undefined });
  });

  it("abre la ficha de un artículo y la copia de otro", async () => {
    get.mockImplementation((r: string) => (r === "/productos/p1" ? Promise.resolve(ARTICULO) : respuesta(r)));
    abrir("/ficha/articulo/p1");
    expect(await screen.findByRole("heading", { name: "Libro técnico" })).toBeInTheDocument();
    cleanup();
    abrir("/ficha/articulo/nuevo?copia=p1");
    await waitFor(() => expect((document.getElementById("ar_nombre") as HTMLInputElement | null)?.value).toBe("Libro técnico (copia)"));
  });

  it("la carta de porte de un albarán llega con lo que propone el servidor", async () => {
    get.mockImplementation((r: string) => (r.startsWith("/cartas-porte/propuesta") ? Promise.reject(new Error("El albarán 7 solo lleva servicios: no hay nada que transportar.")) : respuesta(r)));
    abrir("/ficha/carta-porte/nuevo?albaran=a1");
    expect(await screen.findByText(/solo lleva servicios/)).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/cartas-porte/propuesta?albaranId=a1");
  });

  it("la factura periódica se lee ella sola", async () => {
    get.mockImplementation((r: string) => (r === "/facturas-recurrentes/r1" ? Promise.reject(new Error("La factura periódica no existe.")) : respuesta(r)));
    abrir("/ficha/factura-periodica/r1");
    expect(await screen.findByText("La factura periódica no existe.")).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole("button", { name: "Cerrar" })[0]);
    expect(marco.avisar).toHaveBeenCalledWith("cerrada", { mensaje: undefined, id: undefined });
  });

  it("el puesto de venta va a toda la ventana, y al salir vuelve a la clásica", async () => {
    get.mockImplementation((r: string) => (r === "/tickets/opciones" ? Promise.resolve({ metodos: ["Efectivo"], cobrosMaximos: 10, maximoTicket: 3000 }) : r.startsWith("/tickets") || r.startsWith("/familias") ? Promise.resolve([]) : respuesta(r)));
    abrir("/ficha/tpv/nuevo");
    expect(await screen.findByLabelText("Artículo o código de barras")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Salir" }));
    expect(marco.avisar).toHaveBeenCalledWith("cerrada", expect.anything());
  });

  it("una entidad que no es cliente ni proveedor no existe", async () => {
    abrir("/ficha/tractor/a1");
    expect(await screen.findByRole("alert")).toHaveTextContent("Esta ficha no existe.");
    expect(get).not.toHaveBeenCalled();
  });

  it("sin sesión avisa a la clásica y no pinta nada", async () => {
    auth.autenticado = false;
    abrir("/ficha/cliente/c1");
    await waitFor(() => expect(marco.avisar).toHaveBeenCalledWith("sin-sesion"));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(get).not.toHaveBeenCalled();
  });

  it("abierta fuera del marco, al guardar vuelve a la lista con el aviso", async () => {
    marco.dentro = false;
    abrir("/ficha/cliente/c1");
    await screen.findByRole("dialog", { name: /Mercados Levante SA/ });
    expect(document.documentElement.classList.contains("embebida")).toBe(false);
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByText("Lista de clientes")).toBeInTheDocument();
    expect(screen.getByText("Cliente guardado.")).toBeInTheDocument();
    expect(marco.avisar).not.toHaveBeenCalled();
  });

  it("fuera del marco y sin sesión lleva a la entrada", async () => {
    marco.dentro = false;
    auth.autenticado = false;
    abrir("/ficha/cliente/c1");
    expect(await screen.findByText("Pantalla de entrada")).toBeInTheDocument();
  });
});

import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import {
  consultaEtiquetas,
  consultaListado,
  consultaMailing,
  filtrosListadoIniciales,
  hayFiltros,
  listaEmails,
  nombreArchivoCorrespondencia,
  opcionesEtiquetasIniciales,
  type LineaListadoTerceros,
  type ListadoTerceros as Listado,
  type MailingTerceros,
} from "../lib/listadoTerceros";
import { COMUNICACIONES } from "../components/ContactoSujeto";

const { get, archivo } = vi.hoisted(() => ({ get: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo } }));

import { ListadoTerceros } from "./ListadoTerceros";

// T7e3b: filtro por el consentimiento de comunicaciones comerciales, etiquetas de correspondencia y mailing.

const linea = (l: Partial<LineaListadoTerceros> & Pick<LineaListadoTerceros, "id" | "nombre">): LineaListadoTerceros => ({
  sujetoId: null, codigo: null, nombreComercial: null, nif: null, calle: null, codigoPostal: null, poblacion: null, provincia: null, pais: "ES",
  telefono: null, movil: null, email: null, web: null, contacto: null, comercialId: null, comercial: null, zonaId: null, zona: null, tipo: null,
  formaPago: null, activo: true, fechaAlta: "2026-01-10", fechaBaja: null, potencial: false, esAcreedor: false, tipoAcreedor: null, bloqueo: null,
  motivoBloqueo: null, domicilio: null, comunicaciones: "SinIndicar", fechaComunicaciones: null, ...l,
});

const ALFA = linea({ id: "c1", codigo: "10", nombre: "Alfa Hostelería SL", calle: "Calle de Colón 24", codigoPostal: "46004", poblacion: "Valencia",
  email: "hola@alfa.es", comunicaciones: "Acepta", fechaComunicaciones: "2025-03-12" });
const BETA = linea({ id: "c2", codigo: "2", nombre: "Beta Distribución SL", email: "beta@beta.es", comunicaciones: "Rechaza", fechaComunicaciones: "2025-01-10" });

const CLIENTES: Listado = {
  clase: "Clientes", titulo: "Listado de clientes", fecha: "2026-12-21", agrupacion: "Ninguna", orden: "Nombre", filtros: [],
  grupos: [{ clave: "todos", nombre: "Todos", terceros: [ALFA, BETA] }],
  resumen: { total: 2, conEmail: 2, conTelefono: 0, conBloqueo: 0, deBaja: 0, potenciales: 0 },
};

const FORMATOS = [
  { codigo: "70x37", nombre: "70 × 37 mm · 24 por hoja (3 × 8)", columnas: 3, filas: 8, ancho: 70, alto: 37, porHoja: 24 },
  { codigo: "99x67", nombre: "99,1 × 67,7 mm · 8 por hoja (2 × 4)", columnas: 2, filas: 4, ancho: 99.1, alto: 67.7, porHoja: 8 },
];

function etiquetas(ruta: string) {
  const q = new URLSearchParams(ruta.split("?")[1] ?? "");
  const formato = FORMATOS.find((f) => f.codigo === (q.get("formato") ?? "70x37"))!;
  const copias = Number(q.get("copias") ?? "1");
  const posicion = Number(q.get("posicion") ?? "1");
  const envio = q.get("direccion") === "Envio";
  const lineasAlfa = envio
    ? ["Alfa Hostelería SL", "Almacén Paterna", "Avenida Tres Cruces 8", "46980 Paterna"]
    : ["Alfa Hostelería SL", ...(q.get("conContacto") === "false" ? [] : ["A/A Elena Navarro"]), "Calle de Colón 24", "46004 Valencia"];
  const total = copias;
  return {
    titulo: "Etiquetas de clientes", formato, direccion: envio ? "Envio" : "Fiscal", posicion, copias,
    etiquetas: [{ id: "c1", codigo: "10", nombre: "Alfa Hostelería SL", lineas: lineasAlfa, deEnvio: envio }],
    sinDireccion: ["2 · Beta Distribución SL"], totalEtiquetas: total, hojas: Math.ceil((posicion - 1 + total) / formato.porHoja),
  };
}

function mailing(ruta: string): MailingTerceros {
  const sinIndicar = ruta.includes("incluirSinIndicar=true");
  return {
    titulo: "Mailing a clientes", incluyeSinIndicar: sinIndicar, total: 5,
    destinatarios: [
      { id: "c1", codigo: "10", nombre: "Alfa Hostelería SL", email: "hola@alfa.es", contacto: "Elena Navarro", poblacion: "Valencia", provincia: "Valencia",
        comunicaciones: "Acepta", fechaComunicaciones: "2025-03-12" },
      ...(sinIndicar
        ? [{ id: "c3", codigo: "30", nombre: "Gamma Talleres SA", email: "taller@gamma.es", contacto: null, poblacion: "Alcañiz", provincia: "Teruel",
            comunicaciones: "SinIndicar" as const, fechaComunicaciones: null }]
        : []),
    ],
    excluidos: { rechazan: 1, sinConsentimiento: sinIndicar ? 1 : 2, sinEmail: 1, repetidos: 0, total: sinIndicar ? 3 : 4 },
  };
}

function responder(ruta: string) {
  if (["/comerciales", "/zonas-reparto", "/tipos-tercero", "/proveedores/tipos-acreedor"].includes(ruta)) return Promise.resolve([]);
  if (ruta === "/informes/terceros/etiquetas/formatos") return Promise.resolve(FORMATOS);
  if (ruta.startsWith("/informes/terceros/etiquetas")) return Promise.resolve(etiquetas(ruta));
  if (ruta.startsWith("/informes/terceros/mailing")) return Promise.resolve(mailing(ruta));
  if (ruta.startsWith("/informes/terceros")) return Promise.resolve(CLIENTES);
  return Promise.reject(new Error(`ruta inesperada ${ruta}`));
}

function pintar() {
  return render(
    <MemoryRouter initialEntries={["/listado-terceros"]}>
      <Routes>
        <Route path="/listado-terceros" element={<ListadoTerceros />} />
      </Routes>
    </MemoryRouter>,
  );
}

const llamadas = (prefijo: string) => get.mock.calls.map((c) => String(c[0])).filter((r) => r.startsWith(prefijo));
const ultima = (prefijo: string) => {
  const l = llamadas(prefijo);
  return l[l.length - 1];
};

const escribir = vi.fn();

beforeEach(() => {
  get.mockReset();
  archivo.mockReset();
  escribir.mockReset();
  escribir.mockResolvedValue(undefined);
  get.mockImplementation(responder);
  archivo.mockResolvedValue(new Blob(["%PDF-1.4"], { type: "application/pdf" }));
  URL.createObjectURL = vi.fn(() => "blob:etiquetas");
  URL.revokeObjectURL = vi.fn();
  Object.defineProperty(navigator, "clipboard", { value: { writeText: escribir }, configurable: true });
});

describe("Consultas de etiquetas y mailing", () => {
  it("el filtro de publicidad viaja en la consulta y cuenta como filtro", () => {
    const f = { ...filtrosListadoIniciales(), comunicaciones: "NoRechaza" as const };
    expect(consultaListado(f)).toBe("?comunicaciones=NoRechaza");
    expect(hayFiltros(f)).toBe(true);
  });

  it("las etiquetas solo llevan las opciones cambiadas, detrás de los filtros", () => {
    expect(consultaEtiquetas("", opcionesEtiquetasIniciales())).toBe("");
    const o = { ...opcionesEtiquetasIniciales(), formato: "99x67", direccion: "Envio" as const, conContacto: false, nombreComercial: true, posicion: 3, copias: 2 };
    expect(consultaEtiquetas("?clase=Proveedores", o)).toBe("?clase=Proveedores&formato=99x67&direccion=Envio&conContacto=false&nombreComercial=true&posicion=3&copias=2");
    expect(consultaMailing("", true)).toBe("?incluirSinIndicar=true");
    expect(consultaMailing("?texto=a", false)).toBe("?texto=a");
  });

  it("junta los emails para la copia oculta y nombra los archivos", () => {
    expect(listaEmails(mailing("?incluirSinIndicar=true"))).toBe("hola@alfa.es; taller@gamma.es");
    expect(nombreArchivoCorrespondencia("etiquetas", "ProveedoresYAcreedores", "2026-12-21")).toBe("etiquetas-proveedores-y-acreedores-20261221.pdf");
    expect(nombreArchivoCorrespondencia("mailing", "Clientes", "2026-12-21T10:00:00")).toBe("mailing-clientes-20261221.csv");
    expect(COMUNICACIONES.map((c) => c.nombre)).toEqual(["Sin indicar", "Acepta", "No acepta"]);
  });
});

describe("Listado: publicidad, etiquetas y mailing", () => {
  it("marca a quien no acepta publicidad y filtra por el consentimiento", async () => {
    pintar();
    const tabla = await screen.findByRole("table", { name: "Listado de clientes" });
    const beta = within(tabla).getByRole("button", { name: "Abrir la ficha de Beta Distribución SL" }).closest("tr") as HTMLElement;
    expect(within(beta).getByText("Sin publicidad")).toBeTruthy();
    const alfa = within(tabla).getByRole("button", { name: "Abrir la ficha de Alfa Hostelería SL" }).closest("tr") as HTMLElement;
    expect(within(alfa).queryByText("Sin publicidad")).toBeNull();

    fireEvent.change(screen.getByLabelText("Publicidad por email"), { target: { value: "Acepta" } });
    await waitFor(() => expect(ultima("/informes/terceros")).toBe("/informes/terceros?comunicaciones=Acepta"));
  });

  it("prepara las etiquetas con sus opciones, elige la posición en la hoja e imprime", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    fireEvent.click(screen.getByRole("button", { name: "Etiquetas" }));

    const dialogo = await screen.findByRole("dialog", { name: "Etiquetas de correspondencia" });
    const muestra = await within(dialogo).findByLabelText("Muestra de la primera etiqueta");
    expect(muestra.textContent).toBe("Alfa Hostelería SLA/A Elena NavarroCalle de Colón 2446004 Valencia");
    expect(within(dialogo).getByText(/Sin dirección, no salen: 2 · Beta Distribución SL/)).toBeTruthy();
    expect(within(dialogo).getByText("1 etiqueta").parentElement?.textContent).toBe("1 etiqueta en 1 hoja");
    await waitFor(() => expect(within(dialogo).getAllByRole("button", { name: /Empezar en la posición/ })).toHaveLength(24));

    // La 24 es la última de la hoja: con 3 copias pasa a la siguiente.
    fireEvent.click(within(dialogo).getByRole("button", { name: "Empezar en la posición 24" }));
    fireEvent.change(within(dialogo).getByLabelText("Copias de cada una"), { target: { value: "3" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "De envío" }));
    await waitFor(() => expect(within(dialogo).getByText("3 etiquetas").parentElement?.textContent).toBe("3 etiquetas en 2 hojas (1 × 3 copias) · 1 con dirección de envío"));
    expect(ultima("/informes/terceros/etiquetas")).toBe("/informes/terceros/etiquetas?direccion=Envio&posicion=24&copias=3");
    expect(within(dialogo).getByLabelText("Muestra de la primera etiqueta").textContent).toContain("Almacén Paterna");
    expect(within(dialogo).getByRole("button", { name: "Empezar en la posición 23" }).className).toBe("usada");

    // Una hoja más pequeña: la posición 24 no cabe y vuelve a la primera.
    fireEvent.change(within(dialogo).getByLabelText("Hoja de etiquetas"), { target: { value: "99x67" } });
    await waitFor(() => expect(within(dialogo).getAllByRole("button", { name: /Empezar en la posición/ })).toHaveLength(8));
    expect(within(dialogo).getByRole("button", { name: "Empezar en la posición 1" }).getAttribute("aria-pressed")).toBe("true");

    await waitFor(() => expect(ultima("/informes/terceros/etiquetas")).toBe("/informes/terceros/etiquetas?formato=99x67&direccion=Envio&copias=3"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Imprimir etiquetas" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/informes/terceros/etiquetas/pdf?formato=99x67&direccion=Envio&copias=3"));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("el mailing enseña quién entra y por qué quedan fuera, copia los emails y exporta el CSV", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    fireEvent.click(screen.getByRole("button", { name: "Mailing" }));

    const dialogo = await screen.findByRole("dialog", { name: "Mailing" });
    await within(dialogo).findByText("1 destinatario");
    const fuera = within(dialogo).getByRole("list", { name: "Fuera del mailing" });
    expect(within(fuera).getAllByRole("listitem").map((li) => li.textContent)).toEqual(["1 no acepta publicidad", "2 no lo han indicado", "1 no tiene email"]);
    expect(within(dialogo).getByRole("table", { name: "Destinatarios" }).textContent).toContain("hola@alfa.es");

    fireEvent.click(within(dialogo).getByRole("checkbox", { name: /Incluir clientes que no lo han indicado/ }));
    await within(dialogo).findByText("2 destinatarios");
    expect(ultima("/informes/terceros/mailing")).toBe("/informes/terceros/mailing?incluirSinIndicar=true");
    expect(within(dialogo).getByText("Sin indicar")).toBeTruthy();
    const fueraAhora = within(dialogo).getByRole("list", { name: "Fuera del mailing" });
    expect(within(fueraAhora).getAllByRole("listitem")[1].textContent).toBe("1 potencial sin indicar");

    fireEvent.click(within(dialogo).getByRole("button", { name: "Copiar emails" }));
    await waitFor(() => expect(escribir).toHaveBeenCalledWith("hola@alfa.es; taller@gamma.es"));
    expect(await within(dialogo).findByRole("status")).toBeTruthy();

    fireEvent.click(within(dialogo).getByRole("button", { name: "Exportar CSV" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/informes/terceros/mailing/csv?incluirSinIndicar=true"));
  });
});

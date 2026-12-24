import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { mensajeTraidos, nombreOrigenCambio, numeroCambio, type DivisaConCambio, type TiposTraidos } from "../lib/divisas";
import { fecha } from "../lib/format";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { PonerCambio } from "../components/PonerCambio";
import { FichaDivisa } from "./FichaDivisa";

type Fila = DivisaConCambio & { id: string };

/** Las divisas con su último tipo de cambio: a mano o traído del Banco Central Europeo. Cada una se abre con todos los suyos (/divisas/{código}). */
export function Divisas() {
  const toast = useToast();
  const puede = sesion.tienePermiso("empresa.ajustes");
  const [divisas, setDivisas] = useState<Fila[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [poner, setPoner] = useState(false);
  const [trayendo, setTrayendo] = useState(false);

  const cargar = useCallback(() => {
    api.get<DivisaConCambio[]>("/divisas/cambios").then((l) => setDivisas((l ?? []).map((d) => ({ ...d, id: d.codigo })))).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(divisas, {
    cargar: () => Promise.reject(new Error("Esa divisa no está en la lista.")),
    alFallar: (m) => toast(m, "err"),
  });

  async function traer() {
    setTrayendo(true);
    try {
      toast(mensajeTraidos(await api.post<TiposTraidos>("/tipos-cambio/bce")), "ok");
      cargar();
    } catch (e) {
      toast(e instanceof Error ? e.message : "No se han podido traer.", "err");
    } finally {
      setTrayendo(false);
    }
  }

  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return (divisas ?? []).filter((d) => !q || d.codigo.toLowerCase().includes(q) || d.nombre.toLowerCase().includes(q));
  }, [divisas, busqueda]);

  const columnas: Columna<Fila>[] = [
    { clave: "codigo", titulo: "Código", render: (d) => <strong className="mono">{d.codigo}</strong> },
    { clave: "nombre", titulo: "Divisa", render: (d) => d.nombre },
    { clave: "porEuro", titulo: "Por 1 €", numerica: true, valor: (d) => d.ultimo?.porEuro ?? null, render: (d) => (d.ultimo ? numeroCambio(d.ultimo.porEuro) : "—") },
    { clave: "tasa", titulo: "Euros por unidad", numerica: true, valor: (d) => d.ultimo?.tasaEur ?? null, render: (d) => (d.ultimo ? numeroCambio(d.ultimo.tasaEur) : "—") },
    { clave: "fecha", titulo: "Del día", valor: (d) => d.ultimo?.fecha ?? "", render: (d) => (d.ultimo ? fecha(d.ultimo.fecha) : "—") },
    { clave: "origen", titulo: "De dónde sale", filtro: "opciones", valor: (d) => (d.ultimo ? nombreOrigenCambio(d.ultimo.origen) : ""), render: (d) => (d.ultimo ? nombreOrigenCambio(d.ultimo.origen) : "—") },
    { clave: "cambios", titulo: "Guardados", numerica: true, render: (d) => d.cambios },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/divisas" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaDivisa key={ficha.apertura} divisa={ficha.registro} puede={puede} onCerrar={cerrar} onCambio={cargar} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Divisas</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar divisas" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {puede && (
                <>
                  <button type="button" className="btn small secondary" disabled={trayendo} onClick={() => void traer()}>{trayendo ? "Trayendo…" : "Traer del Banco Central Europeo"}</button>
                  <button type="button" className="btn small" disabled={!divisas?.length} onClick={() => setPoner(true)}>+ Nuevo tipo de cambio</button>
                </>
              )}
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {divisas === null && !error && <p className="muted">Cargando…</p>}
          {divisas && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["divisa", "divisas"]} exportarComo="divisas" claveFila={(d) => d.id} onFila={(d) => abrir(d)} vacio="Ninguna coincide con la búsqueda." />
            </div>
          )}
        </div>
      )}
      {poner && divisas && (
        <PonerCambio divisas={divisas} onCerrar={() => setPoner(false)} onGuardado={() => { setPoner(false); toast("Tipo de cambio guardado.", "ok"); cargar(); }} />
      )}
    </>
  );
}

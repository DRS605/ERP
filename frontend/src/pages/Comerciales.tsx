import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { TIPOS_COMERCIAL, type Comercial, type TipoComercial } from "../lib/comerciales";
import type { Periodo } from "../lib/comisiones";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { FichaComercial } from "./FichaComercial";

type Filtro = "todos" | TipoComercial;

const FECHA = /^\d{4}-\d{2}-\d{2}$/;
/** Periodo de la dirección (?pestana=liquidaciones&desde=…&hasta=…): un enlace abre las liquidaciones de esas fechas. */
const periodoDe = (consulta: URLSearchParams): Periodo | undefined => {
  const desde = consulta.get("desde") ?? "";
  const hasta = consulta.get("hasta") ?? "";
  return FECHA.test(desde) && FECHA.test(hasta) ? { desde, hasta } : undefined;
};

const porcentaje = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 2 })} %`;

/** Comerciales y agentes del grupo: código, clase, NIF, responsable, comisión, clientes que atienden y estado. */
export function Comerciales() {
  const toast = useToast();
  const [comerciales, setComerciales] = useState<Comercial[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<Filtro>("todos");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  // La ficha se abre a página completa con su dirección (/comerciales/{id}, /comerciales/nuevo). La lista no trae
  // los nombres de los clientes y familias de sus comisiones: se abre con la ficha completa.
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(comerciales, {
    cargar: (id) => api.get<Comercial>(`/comerciales/${id}`),
    completar: (c) => api.get<Comercial>(`/comerciales/${c.id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abrirNuevo = () => abrir(null);
  const abrirEdicion = (c: Comercial) => abrir(c);

  const visibles = useMemo(() => (comerciales ?? []).filter((c) => (verBajas || c.activo) && (filtro === "todos" || c.tipo === filtro)), [comerciales, verBajas, filtro]);
  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((c) => [c.codigo, c.nombre, c.nifFiscal, c.email, c.poblacion, c.responsable].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, busqueda]);
  const cuantos = (f: Filtro) => (comerciales ?? []).filter((c) => (verBajas || c.activo) && (f === "todos" || c.tipo === f)).length;
  const bajas = (comerciales ?? []).filter((c) => !c.activo).length;

  const columnas: Columna<Comercial>[] = [
    { clave: "codigo", titulo: "Código", render: (c) => (c.codigo ? <span className="mono">{c.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Nombre",
      valor: (c) => c.nombre, render: (c) => (
        <>
          <strong>{c.nombre}</strong>
          {!c.activo && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "tipo", titulo: "Clase", filtro: "opciones", render: (c) => <span className="pill">{c.tipo === "Agente" ? "Agente" : "Vendedor"}</span> },
    { clave: "nif", titulo: "NIF", render: (c) => <span className="mono">{c.nifFiscal ?? "—"}</span> },
    { clave: "responsable", titulo: "Depende de", render: (c) => c.responsable ?? "—" },
    { clave: "comision", titulo: "Comisión", numerica: true, render: (c) => porcentaje(c.comisionPorcentaje) },
    { clave: "clientes", titulo: "Clientes", numerica: true, render: (c) => c.numClientes ?? 0 },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/comerciales" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaComercial
            key={ficha.apertura}
            comercial={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            periodoLiquidacion={periodoDe(ficha.consulta)}
            onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Comerciales</h1>
            <div className="acciones-lista">
              <div className="segmentado" role="group" aria-label="Clase de comercial">
                {(["todos", ...TIPOS_COMERCIAL.map((t) => t.valor)] as Filtro[]).map((f) => (
                  <button key={f} type="button" className={filtro === f ? "activo" : ""} aria-pressed={filtro === f} onClick={() => setFiltro(f)}>
                    {f === "todos" ? "Todos" : f === "Agente" ? "Agentes" : "Vendedores"} <span className="cuenta">{cuantos(f)}</span>
                  </button>
                ))}
              </div>
              <input className="buscador" type="search" aria-label="Buscar comerciales" placeholder="Buscar" value={busqueda}
                onChange={(e) => setBusqueda(e.target.value)} />
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                  {verBajas ? "Mostrando bajas" : "Incluir bajas"} <span className="cuenta">{bajas}</span>
                </button>
              )}
              <button className="btn small" onClick={abrirNuevo}>+ Nuevo comercial</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {comerciales === null && !error && <p className="muted">Cargando…</p>}

          {comerciales && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["comercial", "comerciales"]}
                claveFila={(c) => c.id}
                onFila={abrirEdicion}
                vacio={busqueda || filtro !== "todos" ? "Ninguno coincide con la búsqueda." : "Aún no hay comerciales. Da de alta el primero."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}

import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { MarcaBloqueo, tieneBloqueo, useBloqueosVigentes } from "../components/BloqueosTercero";
import type { DescripcionTipoAcreedor, Proveedor, TipoAcreedor } from "../lib/tipos";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { FichaProveedor } from "./FichaProveedor";

/** Qué muestra la lista: todos, solo proveedores de la actividad o solo acreedores. */
type Clase = "todos" | "proveedores" | "acreedores";

const CLASES: { valor: Clase; etiqueta: string }[] = [
  { valor: "todos", etiqueta: "Todos" },
  { valor: "proveedores", etiqueta: "Proveedores" },
  { valor: "acreedores", etiqueta: "Acreedores" },
];

/** Proveedores y acreedores; con clase="acreedor" (ruta /acreedores) abre filtrada en los acreedores. */
export function Proveedores({ clase: claseInicial }: { clase?: "acreedor" } = {}) {
  const toast = useToast();
  const [clase, setClase] = useState<Clase>(claseInicial === "acreedor" ? "acreedores" : "todos");
  const [filtroTipo, setFiltroTipo] = useState<TipoAcreedor | "">("");
  const [tiposAcreedor, setTiposAcreedor] = useState<DescripcionTipoAcreedor[]>([]);
  const [proveedores, setProveedores] = useState<Proveedor[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const [soloBloqueados, setSoloBloqueados] = useState(false);

  const cargar = useCallback(() => {
    api.get<Proveedor[]>(verBajas ? "/proveedores?incluirInactivos=true" : "/proveedores").then(setProveedores).catch((e: Error) => setError(e.message));
  }, [verBajas]);
  useEffect(cargar, [cargar]);
  // Las marcas de bloqueo se leen de nuevo cada vez que se recarga la lista (al guardar, bloquear o levantar).
  const bloqueos = useBloqueosVigentes(proveedores);
  useEffect(() => {
    api.get<DescripcionTipoAcreedor[]>("/proveedores/tipos-acreedor").then((t) => setTiposAcreedor(t ?? [])).catch(() => setTiposAcreedor([]));
  }, []);

  // La ficha se abre a página completa con su dirección (/proveedores/{id}, /acreedores/nuevo…).
  const base = claseInicial === "acreedor" ? "/acreedores" : "/proveedores";
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(proveedores, {
    cargar: (id) => api.get<Proveedor>(`/proveedores/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abrirNuevo = () => abrir(null);
  const abrirEdicion = (p: Proveedor) => abrir(p);

  const nombreTipo = useCallback((t: TipoAcreedor | null | undefined) => (t ? tiposAcreedor.find((x) => x.tipo === t)?.nombre ?? t : null), [tiposAcreedor]);
  const deLaClase = useMemo(
    () =>
      (proveedores ?? []).filter((p) =>
        clase === "todos" ? true : clase === "acreedores" ? p.esAcreedor && (!filtroTipo || p.tipoAcreedor === filtroTipo) : !p.esAcreedor,
      ),
    [proveedores, clase, filtroTipo],
  );
  const conBloqueo = useMemo(() => deLaClase.filter((p) => tieneBloqueo("proveedor", bloqueos, p.sujetoId)), [deLaClase, bloqueos]);
  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    const base = soloBloqueados ? conBloqueo : deLaClase;
    if (!q) return base;
    return base.filter((p) =>
      [p.codigo, p.nombre, p.nombreComercial, p.nifFiscal, p.nifIva, p.poblacion, p.email, nombreTipo(p.tipoAcreedor)].some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [deLaClase, conBloqueo, soloBloqueados, busqueda, nombreTipo]);
  const cuantos = (c: Clase) => (proveedores ?? []).filter((p) => (c === "todos" ? true : c === "acreedores" ? p.esAcreedor : !p.esAcreedor)).length;

  const columnas: Columna<Proveedor>[] = [
    { clave: "codigo", titulo: "Código", render: (p) => (p.codigo ? <span className="mono">{p.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Razón social",
      valor: (p) => p.nombre, render: (p) => (
        <>
          <strong>{p.nombre}</strong>
          {p.activo === false && <span className="pill err marca-baja">De baja</span>}
          {p.sujetoId && <MarcaBloqueo rol="proveedor" lista={bloqueos.get(p.sujetoId) ?? []} clase="marca-baja" />}
        </>
      ),
    },
    { clave: "comercial", titulo: "Nombre comercial", render: (p) => p.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (p) => <span className="mono">{p.nifFiscal ?? p.nifIva ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (p) => p.poblacion || "—" },
    {
      clave: "clase",
      titulo: "Clase",
      filtro: "opciones", render: (p) => <span className="pill">{p.esAcreedor ? (p.tipoAcreedor ? `Acreedor · ${nombreTipo(p.tipoAcreedor)}` : "Acreedor") : "Proveedor"}</span>,
    },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (p) => (p.porcentajeIrpfDefecto ? `${p.porcentajeIrpfDefecto}% · ${p.claveRetencion ?? "G01"}` : "—") },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base={base} {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaProveedor
            key={ficha.apertura}
            proveedor={ficha.registro}
            acreedor={clase === "acreedores"}
            tiposAcreedor={tiposAcreedor}
            pestana={ficha.consulta.get("pestana") ?? undefined}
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
            <h1>{clase === "acreedores" ? "Acreedores" : clase === "proveedores" ? "Proveedores" : "Proveedores y acreedores"}</h1>
            <div className="acciones-lista">
              <div className="segmentado" role="group" aria-label="Clase">
                {CLASES.map((c) => (
                  <button key={c.valor} type="button" className={clase === c.valor ? "activo" : ""} aria-pressed={clase === c.valor} onClick={() => { setClase(c.valor); setFiltroTipo(""); }}>
                    {c.etiqueta} <span className="cuenta">{cuantos(c.valor)}</span>
                  </button>
                ))}
              </div>
              {clase === "acreedores" && (
                <select aria-label="Filtrar por tipo de acreedor" value={filtroTipo} onChange={(e) => setFiltroTipo(e.target.value as TipoAcreedor | "")}>
                  <option value="">Todos los tipos</option>
                  {tiposAcreedor.map((t) => (
                    <option key={t.tipo} value={t.tipo}>{t.nombre}</option>
                  ))}
                </select>
              )}
              <input className="buscador" type="search" aria-label="Buscar proveedores" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(conBloqueo.length > 0 || soloBloqueados) && (
                <button type="button" className={soloBloqueados ? "btn small ghost" : "btn small secondary"} aria-pressed={soloBloqueados} onClick={() => setSoloBloqueados((v) => !v)}>
                  Con bloqueo <span className="cuenta">{conBloqueo.length}</span>
                </button>
              )}
              <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                {verBajas ? "Mostrando bajas" : "Incluir bajas"}
              </button>
              <button className="btn small" onClick={abrirNuevo}>{clase === "acreedores" ? "+ Nuevo acreedor" : "+ Nuevo proveedor"}</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {proveedores === null && !error && <p className="muted">Cargando…</p>}

          {proveedores && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={clase === "acreedores" ? ["acreedor", "acreedores"] : ["proveedor", "proveedores"]}
                claveFila={(p) => p.id}
                onFila={abrirEdicion}
                vacio={
                  busqueda || filtroTipo
                    ? "Ninguno coincide con la búsqueda."
                    : soloBloqueados
                      ? "Ninguno tiene bloqueos ni avisos vigentes."
                    : clase === "acreedores"
                      ? "Aún no hay acreedores. Da de alta el primero."
                      : "Aún no hay proveedores. Crea el primero."
                }
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}

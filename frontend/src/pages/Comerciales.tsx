import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { TIPOS_COMERCIAL, type Comercial, type TipoComercial } from "../lib/comerciales";
import { FichaComercial } from "./FichaComercial";

/** Ficha abierta: el comercial (null = alta) y un número de apertura para montarla de nuevo cada vez. */
interface FichaAbierta {
  comercial: Comercial | null;
  apertura: number;
}

type Filtro = "todos" | TipoComercial;

const porcentaje = (n: number) => `${n.toLocaleString("es-ES", { maximumFractionDigits: 2 })} %`;

/** Comerciales y agentes del grupo: código, clase, NIF, responsable, comisión, clientes que atienden y estado. */
export function Comerciales() {
  const toast = useToast();
  const [comerciales, setComerciales] = useState<Comercial[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [filtro, setFiltro] = useState<Filtro>("todos");
  const [verBajas, setVerBajas] = useState(false);
  const [ficha, setFicha] = useState<FichaAbierta | null>(null);

  const cargar = useCallback(() => {
    api.get<Comercial[]>("/comerciales").then(setComerciales).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const abrirNuevo = () => setFicha((f) => ({ comercial: null, apertura: (f?.apertura ?? 0) + 1 }));
  // La lista no trae los nombres de los clientes y familias de sus comisiones: se abre con la ficha completa.
  function abrirEdicion(c: Comercial) {
    api.get<Comercial>(`/comerciales/${c.id}`)
      .then((completo) => setFicha((f) => ({ comercial: completo ?? c, apertura: (f?.apertura ?? 0) + 1 })))
      .catch((e: Error) => toast(e.message || "No se pudo abrir la ficha.", "err"));
  }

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
      render: (c) => (
        <>
          <strong>{c.nombre}</strong>
          {!c.activo && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "tipo", titulo: "Clase", render: (c) => <span className="pill">{c.tipo === "Agente" ? "Agente" : "Vendedor"}</span> },
    { clave: "nif", titulo: "NIF", render: (c) => <span className="mono">{c.nifFiscal ?? "—"}</span> },
    { clave: "responsable", titulo: "Depende de", render: (c) => c.responsable ?? "—" },
    { clave: "comision", titulo: "Comisión", numerica: true, render: (c) => porcentaje(c.comisionPorcentaje) },
    { clave: "clientes", titulo: "Clientes", numerica: true, render: (c) => c.numClientes ?? 0 },
  ];

  return (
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
          <input className="buscador" type="search" aria-label="Buscar comerciales" placeholder="Buscar por código, nombre, NIF o responsable" value={busqueda}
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
            columnas={columnas}
            filas={filtrados}
            claveFila={(c) => c.id}
            onFila={abrirEdicion}
            vacio={busqueda || filtro !== "todos" ? "Ninguno coincide con la búsqueda." : "Aún no hay comerciales. Da de alta el primero."}
          />
        </div>
      )}

      {ficha && (
        <FichaComercial
          key={ficha.apertura}
          comercial={ficha.comercial}
          onCerrar={() => setFicha(null)}
          onGuardado={(_, mensaje) => {
            setFicha(null);
            toast(mensaje, "ok");
            cargar();
          }}
          onCambio={cargar}
        />
      )}
    </div>
  );
}

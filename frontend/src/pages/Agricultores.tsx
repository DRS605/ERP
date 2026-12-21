import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { nombreRegimenAgricultor, type Agricultor } from "../lib/agricultores";
import { FichaAgricultor } from "./FichaAgricultor";

/** Agricultores y socios: la lista y, a página completa, la ficha de cada uno (/agricultores/{id}). */
export function Agricultores() {
  const toast = useToast();
  const [lista, setLista] = useState<Agricultor[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Agricultor[]>(verBajas ? "/agricultores?incluirInactivos=true" : "/agricultores").then(setLista).catch((e: Error) => setError(e.message));
  }, [verBajas]);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista, {
    cargar: (id) => api.get<Agricultor>(`/agricultores/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!lista || !q) return lista ?? [];
    return lista.filter((a) =>
      [a.codigo, a.nombre, a.nombreComercial, a.nifFiscal, a.numeroSocio, a.poblacion, a.email, a.codigoImpuesto, a.proveedorCodigo].some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [lista, busqueda]);

  const columnas: Columna<Agricultor>[] = [
    { clave: "codigo", titulo: "Código", render: (a) => (a.codigo ? <span className="mono">{a.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Nombre",
      valor: (a) => a.nombre,
      render: (a) => (
        <>
          <strong>{a.nombre}</strong>
          {a.activo === false && <span className="pill err marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "comercial", titulo: "Explotación", render: (a) => a.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (a) => <span className="mono">{a.nifFiscal ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (a) => a.poblacion || "—" },
    {
      clave: "socio",
      titulo: "Socio",
      valor: (a) => (a.esSocio ? a.numeroSocio || "Socio" : null),
      render: (a) => (a.esSocio ? <span className={a.fechaBajaSocio ? "pill" : "pill ok"}>Socio {a.numeroSocio ?? ""}</span> : "—"),
    },
    {
      clave: "regimen",
      titulo: "Régimen",
      filtro: "opciones",
      valor: (a) => nombreRegimenAgricultor(a.regimen),
      render: (a) => (
        <>
          {nombreRegimenAgricultor(a.regimen)}
          {a.codigoImpuesto && <span className="mono muted"> · {a.codigoImpuesto}</span>}
        </>
      ),
    },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (a) => (a.porcentajeIrpfDefecto ? `${a.porcentajeIrpfDefecto}% · ${a.claveRetencion ?? "H01"}` : "—") },
    {
      clave: "proveedor",
      titulo: "Se le compra con",
      valor: (a) => a.proveedorCodigo ?? null,
      render: (a) => (a.proveedorId ? <span className="mono">{a.proveedorCodigo ?? "Proveedor"}</span> : "—"),
    },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/agricultores" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaAgricultor
            key={ficha.apertura}
            agricultor={ficha.registro}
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
            <h1>Agricultores y socios</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar agricultores" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                {verBajas ? "Mostrando bajas" : "Incluir bajas"}
              </button>
              <button className="btn small" onClick={() => abrir(null)}>+ Nuevo agricultor</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}

          {lista && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["agricultor", "agricultores"]}
                claveFila={(a) => a.id}
                onFila={(a) => abrir(a)}
                etiquetaFila={(a) => a.nombreComercial || a.nombre}
                vacio={busqueda ? "Ningún agricultor coincide con la búsqueda." : "Aún no hay agricultores ni socios. Da de alta el primero."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}

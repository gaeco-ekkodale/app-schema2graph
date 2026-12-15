// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { rmSync } from 'node:fs'
import { resolve } from 'node:path'
import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import { federation } from '@module-federation/vite'
import { ENV_KEYS } from './env.d.ts'

// public/mock holds the G318 test data for `npm run dev:mock` only - not part of the image.
const dropMockData = (): Plugin => ({
  name: 'schema2graph-drop-mock-data',
  apply: 'build',
  closeBundle() {
    rmSync(resolve(import.meta.dirname, 'dist/mock'), { recursive: true, force: true })
  },
})

// One remote with two exposed modules: the app (menu entry "Schema2Graph") and the viewer "Schema";
// each runs in a container of its own that names one of them (app.mfe.exposedModule).
export default defineConfig(({ command }) => {
  const define: Record<string, string> = {}

  if (command === 'build') {
    // In every build, whatever its mode: placeholders that the Docker entrypoint replaces.
    ENV_KEYS.forEach((key) => {
      define[`import.meta.env.${key}`] = JSON.stringify(`${key}_PLACEHOLDER`)
    })
  }

  return {
    define,
    plugins: [
      react(),
      dropMockData(),
      federation({
        name: 'schema2graph',
        // Same path as before, so the app.mfe.entrypointPath label stays valid.
        filename: 'assets/remoteEntry.js',
        exposes: {
          './Schema2GraphApp': './src/Schema2GraphApp.tsx',
          // The viewer "Schema": its own container with app.mfe.viewer.* labels, same image.
          './Schema2GraphViewer': './src/Schema2GraphViewer.tsx',
        },
        // Must match the host (PluginHost): one React, one router, one OIDC context.
        shared: {
          react: { singleton: true },
          'react-dom': { singleton: true },
          'react-router-dom': { singleton: true },
          'react-oidc-context': { singleton: true },
        },
        dts: false,
      }),
    ],
    build: {
      target: 'esnext',
      minify: false,
      rolldownOptions: {
        input: {}, // No entries, so no classic bundle is generated
      },
    },
    server: {
      host: 'localhost',
      port: 3210,
      headers: {
        'Access-Control-Allow-Origin': '*',
      },
    },
  }
})

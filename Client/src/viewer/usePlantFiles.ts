// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

import { useQuery } from '@tanstack/react-query'
import { backend } from '../api/schema2graph'

/**
 * The two sources of a plant for the viewer: the original PDF and the drawio. The uploaded drawio
 * is shown (not the corrected one): the review overrides live in the app, the viewer shows the
 * source the AI process delivered; positions and keys are the same in both.
 */
export function usePlantFiles(plantId: string | null | undefined, corrected = false) {
  const pdf = useQuery({
    queryKey: ['pdf', plantId],
    queryFn: () => backend.getPdf(plantId!),
    enabled: !!plantId,
    staleTime: Infinity,
  })
  const drawio = useQuery({
    queryKey: ['drawio', plantId, corrected],
    queryFn: () => backend.getDiagram(plantId!, corrected),
    enabled: !!plantId,
    staleTime: Infinity,
  })
  return {
    pdf: { data: pdf.data, isLoading: pdf.isLoading, error: pdf.error },
    drawio: { xml: drawio.data, isLoading: drawio.isLoading, error: drawio.error },
  }
}

import { Skeleton } from "@/components/ui/skeleton";

export default function SocialLeadsLoading() {
  return (
    <div className="space-y-5" aria-busy="true" aria-label="Loading social leads">
      <div className="space-y-2">
        <Skeleton className="h-8 w-44" />
        <Skeleton className="h-3 w-80" />
      </div>
      <Skeleton className="h-16 w-full rounded-xl" />
      {Array.from({ length: 6 }).map((_, i) => <Skeleton key={i} className="h-20 w-full rounded-xl" />)}
    </div>
  );
}

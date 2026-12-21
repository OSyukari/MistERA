local s,id,T=c59930,59930,Era.Tentacle
function s.initial_effect(c)
	T.contact(c,1)
	T.effect(c,1,T.trigger,EVENT_SPSUMMON_SUCCESS,nil,function(e,tp) T.add(tp,s.search,LOCATION_DECK) end,
		function(e,tp) return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end,
		function(e) return e:GetHandler():IsSummonType(SUMMON_TYPE_FUSION) end)
	T.effect(c,2,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,s.nest,nil,nil,s.cost)
end
function s.search(c) return T.card(c) and c:IsAbleToHand() end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local n=math.min(3,Duel.GetLocationCount(tp,LOCATION_SZONE),Duel.GetMatchingGroupCount(T.young,tp,T.pool,0,nil))
	if chk==0 then return n>0 and Duel.IsExistingMatchingCard(T.tribute,tp,LOCATION_MZONE,0,1,nil) end
	local g=T.select(tp,HINTMSG_RELEASE,T.tribute,LOCATION_MZONE,0,1,n,nil)
	e:SetLabel(Duel.Release(g,REASON_COST))
end
function s.nest(e,tp)
	local n=e:GetLabel()
	if n>0 and T.place(tp,T.pool,n)>0 then Era.Trigger(e:GetHandler(),"nest",nil,600) end
end

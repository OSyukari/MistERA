-- Tea Party Sanctus Faction Seia
local s,id=GetID()
local tr=Era.Trinity
function s.initial_effect(c)
	tr.tea(c)
	c:RegisterEffect(tr.effect(c,1,tr.trigger,EVENT_SPSUMMON_SUCCESS,nil,s.summon,s.canSummon,tr.fusionSummoned,tr.placeCost))
	c:RegisterEffect(tr.effect(c,2,EFFECT_TYPE_QUICK_O,EVENT_CHAINING,LOCATION_ONFIELD,s.negate,nil,s.chain))
	local e=tr.effect(c,3,tr.watch,EVENT_PHASE+PHASE_END,LOCATION_SZONE,s.stack,s.canStack,nil,nil,0,false)
	e:SetCountLimit(1)
	c:RegisterEffect(e)
end
function s.filter(c,e,tp)
	return c:IsSetCard(Era.SET_TRINITY) and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
		and c:IsCanBeSpecialSummoned(e,0,tp,false,c:IsLocation(LOCATION_SZONE))
end
function s.canSummon(e,tp)
	return Duel.GetMZoneCount(tp,e:GetHandler())>0 and Duel.IsExistingMatchingCard(s.filter,tp,LOCATION_GRAVE+LOCATION_SZONE,0,1,e:GetHandler(),e,tp)
end
function s.summon(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.filter,tp,LOCATION_GRAVE+LOCATION_SZONE,0,1,1,nil,e,tp):GetFirst()
	if tc then Duel.SpecialSummon(tc,0,tp,tp,false,tc:IsLocation(LOCATION_SZONE),POS_FACEUP) end
end
function s.chain(e,tp,eg,ep,ev,re,r,rp)
	return rp~=tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainDisablable(ev)
end
function s.other(c) return c:IsFaceup() and c:IsSetCard(Era.SET_TEAPARTY) end
function s.negate(e,tp,eg,ep,ev,re)
	if Duel.NegateEffect(ev) and re:GetHandler():IsRelateToEffect(re)
		and Duel.IsExistingMatchingCard(s.other,tp,LOCATION_MZONE,0,1,e:GetHandler()) then
		Duel.Destroy(re:GetHandler(),REASON_EFFECT)
	end
end
function s.recycle(c) return c:IsFaceup() and c:IsSetCard(Era.SET_TRINITY) and c:IsAbleToDeck() end
function s.canStack(e,tp)
	return Duel.IsExistingMatchingCard(s.recycle,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,nil)
end
function s.stack(e,tp)
	if not e:GetHandler():IsRelateToEffect(e) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.recycle,tp,LOCATION_GRAVE+LOCATION_REMOVED,0,1,3,nil)
	if #g==0 or Duel.SendtoDeck(g,nil,SEQ_DECKTOP,REASON_EFFECT)==0 then return end
	local n=g:FilterCount(Card.IsLocation,nil,LOCATION_DECK)
	if n>1 then Duel.SortDecktop(tp,tp,n) end
	Duel.Draw(tp,1,REASON_EFFECT)
end

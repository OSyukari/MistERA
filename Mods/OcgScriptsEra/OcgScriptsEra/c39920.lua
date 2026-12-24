-- ロブストクラブ・オーク
local s,id=GetID()
local O=Era.Orc
function s.initial_effect(c)
	O.mainDeck(c,id)
	-- ERB CARDCAN permits free chaining only while the female condition holds.
	local burn=Effect.CreateEffect(c)
	burn:SetDescription(aux.Stringid(id,1))
	burn:SetCategory(CATEGORY_DESTROY+CATEGORY_DAMAGE)
	burn:SetType(EFFECT_TYPE_IGNITION)
	burn:SetRange(LOCATION_MZONE)
	burn:SetCountLimit(1,id)
	burn:SetCondition(function(e,tp) return not O.opponentFemale(tp) end)
	burn:SetTarget(s.target)
	burn:SetOperation(s.destroy)
	c:RegisterEffect(burn)
	local quick=burn:Clone()
	quick:SetType(EFFECT_TYPE_QUICK_O)
	quick:SetCode(EVENT_FREE_CHAIN)
	quick:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_MAIN_END)
	quick:SetCondition(function(e,tp) return Duel.IsMainPhase() and O.opponentFemale(tp) end)
	c:RegisterEffect(quick)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local g=Duel.GetMatchingGroup(aux.TRUE,tp,LOCATION_MZONE,LOCATION_MZONE,nil)
	if chk==0 then return #g>0 end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,g,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,1000)
end
function s.destroy(e,tp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local tc=Duel.SelectMatchingCard(tp,aux.TRUE,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil):GetFirst()
	if tc and Duel.Destroy(tc,REASON_EFFECT)>0 then
		Duel.Damage(1-tp,1000,REASON_EFFECT)
		if Era.IsFemale(tc) then Era.Trigger(c,"destroy",tc,0,c,tp) end
	end
end

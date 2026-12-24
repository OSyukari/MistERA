-- Climax Magic Genni (39860)
-- JP 39860_絶頂魔導 ジェニー.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	Era.ClimaxMagic.RegisterPendulumBase(c,id,true)
	-- M①: Quick Effect: shuffle 1 Climax Magic Normal/Quick-Play Spell or Normal Trap from GY to Deck, apply its activation effect, then place self in S/T Zone
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,1))
	e1:SetCategory(CATEGORY_TODECK)
	e1:SetType(EFFECT_TYPE_QUICK_O)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetRange(LOCATION_MZONE)
	e1:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e1:SetCountLimit(1,id+100000)
	e1:SetTarget(s.cptg)
	e1:SetOperation(s.cpop)
	c:RegisterEffect(e1)
end

function s.cpfilter(c)
	return Era.ClimaxMagic.IsCopyableST(c,true) and c:IsAbleToDeck()
end
function s.cptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(s.cpfilter,tp,LOCATION_GRAVE,0,1,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_GRAVE)
end
function s.cpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local tc=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.cpfilter),tp,LOCATION_GRAVE,0,1,1,nil):GetFirst()
	if not tc or Duel.SendtoDeck(tc,nil,SEQ_DECKSHUFFLE,REASON_EFFECT)==0 then return end
	Era.ClimaxMagic.ApplySTEffect(tc,e,tp,eg,ep,ev,re,r,rp)
	if c:IsRelateToEffect(e) and c:IsLocation(LOCATION_MZONE) and Duel.GetLocationCount(tp,LOCATION_SZONE)>0 then
		Era.ClimaxMagic.PlaceInSZone(c,tp,tp)
	end
end

-- MIA Power Cell. A persistent generated monster, never Summonable.
local s,id=GetID()
function s.initial_effect(c)
	c:SetStatus(STATUS_NO_LEVEL,true)
	for _,code in ipairs({EFFECT_CANNOT_SUMMON,EFFECT_CANNOT_MSET,EFFECT_SPSUMMON_CONDITION}) do
		local forbid=Effect.CreateEffect(c)
		forbid:SetType(EFFECT_TYPE_SINGLE)
		forbid:SetCode(code)
		forbid:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		c:RegisterEffect(forbid)
	end
	for _,code in ipairs({EFFECT_UPDATE_ATTACK,EFFECT_UPDATE_DEFENSE}) do
		local boost=Effect.CreateEffect(c)
		boost:SetType(EFFECT_TYPE_FIELD)
		boost:SetCode(code)
		boost:SetRange(LOCATION_REMOVED)
		boost:SetTargetRange(0,LOCATION_MZONE)
		boost:SetTarget(function(_,tc) return Era.MIA.darkMachine(tc) end)
		boost:SetValue(100)
		c:RegisterEffect(boost)
	end
	local heal=Effect.CreateEffect(c)
	heal:SetCategory(CATEGORY_RECOVER)
	heal:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	heal:SetCode(EVENT_PHASE+PHASE_END)
	heal:SetRange(LOCATION_REMOVED)
	heal:SetCountLimit(1)
	heal:SetCondition(function(e,tp) return Duel.GetTurnPlayer()~=tp end)
	heal:SetOperation(function(e,tp)
		local tc=e:GetHandler()
		if Era.OriginCode(tc)~=id then Era.Trigger(tc,"living_part",tc,200,tc) end
		Duel.Recover(1-tp,200,REASON_EFFECT)
	end)
	c:RegisterEffect(heal)
end

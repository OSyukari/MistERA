--A閃刀空域－ショーエリア / A-Sky Striker Airspace - Show Stage
local s,id=c39711,39711
function s.initial_effect(c)
	--① Continuous: Non-"A-Sky Striker Ace" Female monsters on the field lose 1500 ATK
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e1:SetTarget(s.atktg)
	e1:SetValue(-1500)
	c:RegisterEffect(e1)
	--①b Continuous: Non-"A-Sky Striker Ace" Female monsters on your field and Female monsters on opp field become Attack Position
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_SET_POSITION)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetTarget(s.posown)
	e2:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e2)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD)
	e3:SetCode(EFFECT_SET_POSITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetTargetRange(0,LOCATION_MZONE)
	e3:SetTarget(s.posopp)
	e3:SetValue(POS_FACEUP_ATTACK)
	c:RegisterEffect(e3)
	--Reaction event (End Phase): livestream exposure on non-"A-Sky Striker Ace" Female monsters
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCountLimit(1)
	e4:SetOperation(s.expop)
	c:RegisterEffect(e4)
end

function s.atktg(e,c)
	return c:IsFaceup() and Era.IsFemale(c) and not c:IsSetCard(SET_A_SKY_STRIKER_ACE)
end
function s.posown(e,c)
	return c:IsFaceup() and Era.IsFemale(c) and not c:IsSetCard(SET_A_SKY_STRIKER_ACE)
end
function s.posopp(e,c)
	return c:IsFaceup() and Era.IsFemale(c)
end
function s.expop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	-- JP 39711 L118-142: own field (skipping A-Sky Striker Ace) first, then opponent field.
	-- Solo EROTIC_MOVE("晒しもの", target) with no partner; fan-out runs in EraDuelEvents.
	local g=Group.CreateGroup()
	local own=Duel.GetMatchingGroup(function(tc)
		return tc:IsFaceup() and Era.IsFemale(tc) and not tc:IsSetCard(SET_A_SKY_STRIKER_ACE)
	end,tp,LOCATION_MZONE,0,nil)
	local opp=Duel.GetMatchingGroup(function(tc)
		return tc:IsFaceup() and Era.IsFemale(tc)
	end,tp,0,LOCATION_MZONE,nil)
	g:Merge(own)
	g:Merge(opp)
	if #g>0 then
		Era.Trigger(c,"expose",g,0,c)
	end
end

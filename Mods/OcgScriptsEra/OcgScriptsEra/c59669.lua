--The Evil★Wins! Ki-sikil & Lil-la (eraOCG2 59669)
local s,id=c59669,59669
function s.initial_effect(c)
	--Link Summon: 2+ monsters, including an "Evil★Win" monster; must be Link Summoned
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,4,s.lcheck)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.linklimit)
	c:RegisterEffect(e0)
	--① Continuous (handled by Era.LiveWinCoin / Era.LiveWinDice): OPT treat 1 Tails as Heads or all rolls <=3 as 7
	--② +1000 ATK while both Ki-sikil & Lil-la monster exist in your GY
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetCondition(s.atkcon)
	e2:SetValue(1000)
	c:RegisterEffect(e2)
	--③ Once per turn, cannot be destroyed or banished by opponent's card effects
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e3:SetCountLimit(1,id+201000000)
	e3:SetValue(s.indval)
	c:RegisterEffect(e3)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_CONTINUOUS+EFFECT_TYPE_SINGLE)
	e4:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCode(EFFECT_SEND_REPLACE)
	e4:SetCountLimit(1,id+201000000)
	e4:SetTarget(s.remtg)
	e4:SetValue(aux.FALSE)
	c:RegisterEffect(e4)
end
function s.lcheck(g,lc)
	return g:IsExists(Card.IsLinkSetCard,1,nil,SET_EVIL_WIN)
end
function s.atkcon(e)
	local tp=e:GetHandlerPlayer()
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsSetCard(SET_KISIKIL) and tc:IsType(TYPE_MONSTER) end,tp,LOCATION_GRAVE,0,1,nil)
		and Duel.IsExistingMatchingCard(function(tc) return tc:IsSetCard(SET_LILLA) and tc:IsType(TYPE_MONSTER) end,tp,LOCATION_GRAVE,0,1,nil)
end
function s.indval(e,re,r,rp)
	return bit.band(r,REASON_EFFECT)~=0 and rp==1-e:GetHandlerPlayer()
end
function s.remtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:GetDestination()==LOCATION_REMOVED and bit.band(r,REASON_EFFECT)~=0 and rp==1-tp end
	return true
end

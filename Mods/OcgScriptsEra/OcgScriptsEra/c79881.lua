-- Duel Intruder (79881)
-- JP 79881_決闘の闖入者.ERB
local s,id=GetID()

local function has_magical_penis(tp)
	if Era and Era.HasMagicalPenis then return Era.HasMagicalPenis(tp) end
	return (EraDuelistAttack and (EraDuelistAttack[tp] or 0)>=2500)
		or Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79882) end,tp,LOCATION_ONFIELD,0,1,nil)
end

function s.initial_effect(c)
	-- ① If you control no monsters: SS 1 "Duelist" (9990) from outside the Duel in Attack Position;
	-- if giant penis (ATK 2500+), also add 1 "Magical Dick" (79882) from outside the Duel to hand.
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==0
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,0)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local c=e:GetHandler()
	local tk=Duel.CreateToken(tp,9990)
	local bonus=has_magical_penis(tp)
	if tk and Duel.SpecialSummon(tk,0,tp,tp,false,false,POS_FACEUP_ATTACK)>0 then
		if bonus then
			local eq=Duel.CreateToken(tp,79882)
			if eq then
				Duel.SendtoHand(eq,tp,REASON_EFFECT)
				Duel.ConfirmCards(1-tp,eq)
			end
		end
		Era.Trigger(c,"entry",nil,bonus and 1 or 0,nil,tp,0)
	end
end

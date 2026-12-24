-- Trainer's Skill - Ecstasy Break (79880)
-- JP 79880_調教師のスキル.ERB
local s,id=GetID()

local function has_magical_penis(tp)
	if Era and Era.HasMagicalPenis then return Era.HasMagicalPenis(tp) end
	return (EraDuelistAttack and (EraDuelistAttack[tp] or 0)>=2500)
		or Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79882) end,tp,LOCATION_ONFIELD,0,1,nil)
end

function s.initial_effect(c)
	-- ① Caress all opponent's face-up gendered monsters and burn 300 per climax
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(aux.TRUE,tp,0,LOCATION_MZONE,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,0)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tech=math.max(1,(EraDuelistTechnique and EraDuelistTechnique[tp]) or 2)
	local intensity=tech*50
	local extra=has_magical_penis(tp)
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and Era.IsGendered(tc) end,tp,0,LOCATION_MZONE,nil)
	local hitsPerTarget=math.max(1,tech//2)
	local totalHits=0
	for tc in aux.Next(g) do
		Era.Trigger(c,"caress",tc,intensity,nil,tp,0)
		totalHits=totalHits+hitsPerTarget
	end
	if extra and #g>0 then
		local idx=0
		for tc in aux.Next(g) do
			idx=idx+1
			Era.Trigger(c,"caress_bonus",tc,intensity,nil,tp,idx>1 and 1 or 0)
			totalHits=totalHits+hitsPerTarget
		end
	end
	if totalHits>0 then
		Duel.Damage(1-tp,totalHits*300,REASON_EFFECT)
	end
end

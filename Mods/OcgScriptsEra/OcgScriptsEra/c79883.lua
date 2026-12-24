-- Sex Match Battle (79883)
-- JP 79883_性交三本勝負.ERB
local s,id=GetID()

local function has_magical_penis(tp)
	if Era and Era.HasMagicalPenis then return Era.HasMagicalPenis(tp) end
	return (EraDuelistAttack and (EraDuelistAttack[tp] or 0)>=2500)
		or Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(79882) end,tp,LOCATION_ONFIELD,0,1,nil)
end

function s.initial_effect(c)
	-- ① Pay 2000 LP; 3-round sex match with opponent duelist, mutual burn damage
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCost(s.cost)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.CheckLPCost(tp,2000) end
	Duel.PayLPCost(tp,2000)
end

function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,PLAYER_ALL,0)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local oppCode=Era.DuelistCode(1-tp)
	if oppCode<=0 then
		Era.Trigger(c,"no_target",nil,0,nil,tp,0)
		return
	end
	local ownTech=math.max(1,(EraDuelistTechnique and EraDuelistTechnique[tp]) or 2)
	local oppTech=math.max(1,(EraDuelistTechnique and EraDuelistTechnique[1-tp]) or 2)
	local ownShape=(EraDuelistShapeDamage and EraDuelistShapeDamage[tp]) or 0
	local ownPower=ownShape>0 and (ownShape//10) or (ownTech*50)
	if has_magical_penis(tp) and ownShape>0 then ownPower=ownPower*2 end
	if ownPower<100 then ownPower=math.max(100,ownTech*50) end
	local oppPower=math.max(100,oppTech*50)

	local oppGender=EraGenderTable and EraGenderTable[oppCode] or ERA_GENDER_FEMALE
	local trig="match_female"
	if oppGender==ERA_GENDER_MALE then
		trig="match_male"
	elseif oppGender==ERA_GENDER_FUTANARI then
		trig="match_futa"
	end
	Era.Trigger(c,trig,nil,math.min(500,ownPower),nil,tp,0)

	local oppClimaxes=3*math.max(1,ownPower//100)
	local ownClimaxes=3*math.max(1,oppPower//100)
	Duel.Damage(1-tp,oppClimaxes*200,REASON_EFFECT)
	Duel.Damage(tp,ownClimaxes*200,REASON_EFFECT)
end

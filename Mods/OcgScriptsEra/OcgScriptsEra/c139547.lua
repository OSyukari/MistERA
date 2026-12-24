-- Yougan Little Girl Lava❤Golem (139547)
-- JP 39547_幼玩の幼火.ERB (@CARD_139547)
local s,id=GetID()
local SET_YOUGAN=SET_YOUGAN or 0xe7d

local function is_female_duelist(p)
	local code=Era.DuelistCode(p)
	if code<=0 then return false end
	local g=EraGenderTable and EraGenderTable[code]
	return g==ERA_GENDER_FEMALE
end

local function pick_molest_trigger(p,count)
	local female=is_female_duelist(p)
	local pool
	if female then
		if count==0 then
			pool={"kiss_f"}
		elseif count<=2 then
			pool={"breast_suck","fingering","cunnilingus"}
		elseif count==3 then
			pool={"kiss_f","breast_suck","fingering","cunnilingus"}
		elseif count<=10 then
			pool={"fingering","cunnilingus","tribadism","rimming"}
		else
			pool={"kiss_f","fingering","cunnilingus","tribadism","rimming"}
		end
	else
		if count==0 then
			pool={"kiss_m"}
		elseif count==1 or count==3 then
			pool={"handjob","blowjob"}
		elseif count==2 then
			pool={"kiss_m","handjob","blowjob"}
		elseif count<=10 then
			pool={"handjob","blowjob","sex_m","anal_m"}
		else
			pool={"kiss_m","handjob","blowjob","sex_m","anal_m"}
		end
	end
	return pool[math.random(#pool)]
end

function s.initial_effect(c)
	-- ① On Maximum Summon: Tribute all opponent's monsters, give control of all your monsters to opponent, bounce all S/Ts
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_RELEASE+CATEGORY_CONTROL+CATEGORY_TOHAND)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCondition(function(e) return e:GetHandler():GetFlagEffect(id)>0 end)
	e1:SetOperation(s.sumop)
	c:RegisterEffect(e1)
	-- ②a Cannot be Tributed or used as material
	for _,code in ipairs({
		EFFECT_UNRELEASABLE_SUM,EFFECT_UNRELEASABLE_NONSUM,
		EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
		EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL
	}) do
		local el=Effect.CreateEffect(c)
		el:SetType(EFFECT_TYPE_SINGLE)
		el:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE)
		el:SetCode(code)
		el:SetRange(LOCATION_MZONE)
		el:SetValue(1)
		c:RegisterEffect(el)
	end
	-- ②b Controller cannot Special Summon
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	e2:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(1,0)
	c:RegisterEffect(e2)
	-- ②c Monsters in controller's hand gain 4 Levels
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD)
	e2b:SetCode(EFFECT_UPDATE_LEVEL)
	e2b:SetRange(LOCATION_MZONE)
	e2b:SetTargetRange(LOCATION_HAND,0)
	e2b:SetValue(4)
	c:RegisterEffect(e2b)
	-- ②d Each time opponent activates a non-"Yougan" card/effect: gain 500 ATK, controller takes 500 damage + molest event
	local e2c=Effect.CreateEffect(c)
	e2c:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e2c:SetCode(EVENT_CHAINING)
	e2c:SetRange(LOCATION_MZONE)
	e2c:SetCondition(s.burncon)
	e2c:SetOperation(s.burnop)
	c:RegisterEffect(e2c)
	-- ③ Battle Phase Quick Effect (HOPT): Discard 1 Spell; flip all opponent's face-up cards face-down
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_POSITION)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id)
	e3:SetCondition(s.poscon)
	e3:SetCost(s.poscost)
	e3:SetTarget(s.postg)
	e3:SetOperation(s.posop)
	c:RegisterEffect(e3)
end

function s.sumop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local oppM=Duel.GetMatchingGroup(aux.TRUE,tp,0,LOCATION_MZONE,nil)
	if #oppM>0 then
		Duel.Release(oppM,REASON_EFFECT)
	end
	local ownM=Duel.GetMatchingGroup(aux.TRUE,tp,LOCATION_MZONE,0,nil)
	if #ownM>0 then
		Duel.GetControl(ownM,1-tp)
	end
	local st=Duel.GetMatchingGroup(aux.TRUE,tp,LOCATION_SZONE,LOCATION_SZONE,nil)
	if #st>0 then
		Duel.SendtoHand(st,nil,REASON_EFFECT)
	end
	local victim=1-tp
	if Era.DuelistCode(victim)>0 then
		Era.Trigger(c,is_female_duelist(victim) and "imprison_f" or "imprison_m",nil,0,nil,victim,0)
	end
end

function s.burncon(e,tp,eg,ep,ev,re,r,rp)
	if not e:GetHandler():IsFaceup() then return false end
	if rp~=1-tp then return false end
	local rc=re:GetHandler()
	return not (rc and rc:IsSetCard(SET_YOUGAN))
end

function s.burnop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local count=c:GetFlagEffectLabel(id+1) or 0
	if c:GetFlagEffect(id+1)==0 then
		c:RegisterFlagEffect(id+1,RESET_EVENT+RESETS_STANDARD,0,1,count+1)
	else
		c:SetFlagEffectLabel(id+1,count+1)
	end
	if Era.DuelistCode(tp)>0 then
		local trig=pick_molest_trigger(tp,count)
		Era.Trigger(c,trig,nil,count,nil,tp,0)
	end
	Duel.Damage(tp,500,REASON_EFFECT)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(500)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	c:RegisterEffect(e1)
	if Duel.GetLP(tp)<=0 and Era.DuelistCode(tp)>0 then
		Era.Trigger(c,is_female_duelist(tp) and "finish_f" or "finish_m",nil,0,nil,tp,0)
	end
end

function s.poscon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph>=PHASE_BATTLE_START and ph<=PHASE_BATTLE
end

function s.poscost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(function(tc) return tc:IsType(TYPE_SPELL) and tc:IsDiscardable() end,tp,LOCATION_HAND,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DISCARD)
	local g=Duel.SelectMatchingCard(tp,function(tc) return tc:IsType(TYPE_SPELL) and tc:IsDiscardable() end,tp,LOCATION_HAND,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST+REASON_DISCARD)
end

function s.postg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCanTurnSet() end,tp,0,LOCATION_ONFIELD,1,nil) end
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsCanTurnSet() end,tp,0,LOCATION_ONFIELD,nil)
	Duel.SetOperationInfo(0,CATEGORY_POSITION,g,#g,0,0)
end

function s.posop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Era.DuelistCode(tp)>0 then
		Era.Trigger(c,"atk_golem",nil,0,nil,tp,0)
	end
	local mg=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsCanTurnSet() end,tp,0,LOCATION_MZONE,nil)
	if #mg>0 then
		Duel.ChangePosition(mg,POS_FACEDOWN_DEFENSE)
	end
	local sg=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and tc:IsCanTurnSet() end,tp,0,LOCATION_SZONE,nil)
	if #sg>0 then
		Duel.ChangePosition(sg,POS_FACEDOWN)
	end
end

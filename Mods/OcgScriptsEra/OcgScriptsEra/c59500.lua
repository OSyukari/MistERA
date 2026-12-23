--閃刀隷＝ゼロ / Sky Striker Slave = Zero
local s,id=c59500,59500
function s.initial_effect(c)
	--Link Summon: 2 LIGHT and/or DARK monsters, including a Female monster
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,s.matfilter,2,2,s.lcheck)
	--① HOPT: If Special Summoned: Add 1 "E.R.A" Trap from Deck or GY to hand
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.thtg)
	e1:SetOperation(s.thop)
	c:RegisterEffect(e1)
	--② Continuous: Cannot be used as Fusion/Synchro/Xyz/Link material
	for _,mcode in ipairs({EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}) do
		local em=Effect.CreateEffect(c)
		em:SetType(EFFECT_TYPE_SINGLE)
		em:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		em:SetCode(mcode)
		em:SetValue(1)
		c:RegisterEffect(em)
	end
	--②b Continuous: Opponent cannot target other cards you control for attacks or card effects
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_CANNOT_SELECT_BATTLE_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(0,LOCATION_MZONE)
	e2:SetValue(s.atlimit)
	c:RegisterEffect(e2)
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_FIELD)
	e2b:SetCode(EFFECT_CANNOT_BE_EFFECT_TARGET)
	e2b:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e2b:SetRange(LOCATION_MZONE)
	e2b:SetTargetRange(LOCATION_ONFIELD,0)
	e2b:SetTarget(s.tglimit)
	e2b:SetValue(aux.tgoval)
	c:RegisterEffect(e2b)
	--③ Continuous replacement: If this card would be destroyed by battle or card effect, both players can gain 1500 LP instead
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_DESTROY_REPLACE)
	e3:SetRange(LOCATION_MZONE)
	e3:SetTarget(s.reptg)
	c:RegisterEffect(e3)
	--Flavor trigger: when you take battle damage involving this 0 ATK card
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_BATTLE_DAMAGE)
	e4:SetRange(LOCATION_MZONE)
	e4:SetCondition(s.bdcon)
	e4:SetOperation(s.bdop)
	c:RegisterEffect(e4)
end

function s.matfilter(c)
	return c:IsLinkAttribute(ATTRIBUTE_LIGHT+ATTRIBUTE_DARK)
end
function s.lcheck(g,lc)
	return g:IsExists(Era.IsFemale,1,nil)
end

function s.thfilter(c)
	return Era.IsEraCard(c) and c:IsType(TYPE_TRAP) and c:IsAbleToHand()
end
function s.thtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK+LOCATION_GRAVE,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.thop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.thfilter),tp,LOCATION_DECK+LOCATION_GRAVE,0,1,1,nil)
	if #g>0 then
		Duel.SendtoHand(g,nil,REASON_EFFECT)
		Duel.ConfirmCards(1-tp,g)
	end
end

function s.atlimit(e,c)
	return c~=e:GetHandler()
end
function s.tglimit(e,c)
	return c~=e:GetHandler()
end

function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return not c:IsReason(REASON_REPLACE) and c:IsReason(REASON_BATTLE+REASON_EFFECT) end
	if Duel.SelectEffectYesNo(tp,c,96) then
		Duel.Recover(tp,1500,REASON_EFFECT)
		Duel.Recover(1-tp,1500,REASON_EFFECT)
		Era.NotifyCards(tp,c)
		Stage.Notify("duel:59500:zero_torture",tp,id,500,2,tp,26077387,tp,37351133)
		return true
	end
	return false
end

function s.bdcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return ep==tp and c:GetAttack()==0 and (Duel.GetAttacker()==c or Duel.GetAttackTarget()==c)
end
function s.bdop(e,tp,eg,ep,ev,re,r,rp)
	-- JP 59500 L189-193: distinct battle-damage line (L191) and dynamic intensity = damage taken (ev).
	Era.NotifyCards(tp,e:GetHandler())
	Stage.Notify("duel:59500:zero_battle",tp,id,ev,2,tp,26077387,tp,37351133)
end
